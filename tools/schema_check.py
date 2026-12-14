# -*- coding: utf-8 -*-
"""
mod manifest validator — needs neither the game nor a compile, so it runs on CI as is.

[Why it exists]
design/mod.schema.json is read by three parties: the plugin, Tonic, Syrup. The plugin
carries its own reader (shared/ModManifest.cs) because it cannot depend on Python.
Having two independent implementations is useful only if they are held against each
other — otherwise the day one of them changes, the other quietly disagrees and nobody
finds out until a player's mod refuses to load.

So this file checks three things the C# side cannot check for itself:

    (1) design/mod.schema.json is well formed, and every name it requires exists
    (2) the schema integer in the JSON equals SupportedSchema in shared/ModManifest.cs
    (3) every mod.json in the repository validates against that schema

Rule (2) is the one worth the trouble: a mismatch there is a contract split, and
nothing else in the project would notice it.

[What it does NOT do]
It is not a general JSON Schema implementation. It understands the keywords this
schema actually uses: type, required, properties, additionalProperties, enum, const,
pattern, minLength, items. A schema that grows a keyword outside this list is
reported as unsupported rather than silently ignored — an ignored keyword is a rule
nobody enforces.

Usage:
    python tools/schema_check.py [repo root]
Exit code: 0 = all passed; 1 = something failed
"""
import json
import re
import sys
import pathlib

try:
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
except Exception:
    pass

ROOT = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else '.')
SCHEMA_PATH = ROOT / 'design' / 'mod.schema.json'
MANIFEST_CS = ROOT / 'shared' / 'ModManifest.cs'

# Every directory under the repo root that may hold mod.json samples or templates.
# A stray one is not a failure — only a mod.json that exists and does not validate is.
SEARCH_DIRS = ['design', 'syrup', 'tonic', 'tests', 'samples']
PRUNE = {'node_modules', '.git', 'bin', 'obj', 'dist'}

KNOWN_KEYWORDS = {
    '$schema', '$id', 'title', 'description', 'type', 'required', 'properties',
    'additionalProperties', 'enum', 'const', 'pattern', 'minLength', 'items',
}

fails, warns = [], []


def fail(msg):
    fails.append(msg)
    print(f'  [FAIL] {msg}')


def warn(msg):
    warns.append(msg)
    print(f'  [WARN] {msg}')


def ok(msg):
    print(f'  [ok]   {msg}')


# ---------------------------------------------------------------- schema itself

def walk_schema(node, where, seen_keywords):
    """Collect the keyword set used anywhere in the schema, and check its shape."""
    if isinstance(node, dict):
        for k, v in node.items():
            if k in ('properties',) and isinstance(v, dict):
                seen_keywords.add(k)
                for pname, pnode in v.items():
                    walk_schema(pnode, f'{where}.properties.{pname}', seen_keywords)
                continue
            if k == 'items':
                seen_keywords.add(k)
                walk_schema(v, f'{where}.items', seen_keywords)
                continue
            if k in ('$schema', '$id', 'title', 'description'):
                continue
            seen_keywords.add(k)
            if k == 'type' and v not in ('object', 'string', 'array', 'integer', 'number', 'boolean'):
                fail(f'{where}.type 用了不认识的值 {v!r}')
            if k == 'pattern':
                try:
                    re.compile(v)
                except re.error as e:
                    fail(f'{where}.pattern 不是合法正则：{e}')
            if k == 'additionalProperties' and not isinstance(v, bool):
                fail(f'{where}.additionalProperties 只支持 bool')
            if k == 'enum' and not isinstance(v, list):
                fail(f'{where}.enum 不是数组')
    elif isinstance(node, list):
        for i, item in enumerate(node):
            walk_schema(item, f'{where}[{i}]', seen_keywords)


def check_schema_file():
    print('design/mod.schema.json')
    if not SCHEMA_PATH.exists():
        fail(f'找不到 {SCHEMA_PATH}')
        return None

    try:
        spec = json.loads(SCHEMA_PATH.read_text(encoding='utf-8'))
    except Exception as e:
        fail(f'不是合法 JSON：{e}')
        return None

    used = set()
    walk_schema(spec, 'root', used)

    unknown = sorted(k for k in used if k not in KNOWN_KEYWORDS)
    if unknown:
        fail(f'用了本检查器不认识的关键字：{", ".join(unknown)} —— 不认识就不校验，等于规则没写')

    required = spec.get('required', [])
    props = spec.get('properties', {})
    for name in required:
        if name not in props:
            fail(f'required 里有 {name!r}，但 properties 里没有定义它')
    # Deliberately no warning for optional properties. Every run would print the
    # same five lines about author/description/targets/requires/provides, and a
    # warning that is always there is a warning nobody reads — which is worse than
    # no warning at all, because it teaches people to skip the section.

    schema_node = props.get('schema', {})
    if 'const' not in schema_node:
        fail('properties.schema 没有 const —— 读的人就没法判断版本')
    elif not isinstance(schema_node['const'], int):
        fail('properties.schema.const 不是整数')

    ok(f'{len(props)} 个字段，{len(required)} 个必填')
    return spec


def check_schema_integer_agrees(spec):
    """The C# reader hard-codes its supported integer; the two must agree."""
    print('schema 整数与 shared/ModManifest.cs 一致性')
    if spec is None:
        warn('schema 读不出来，跳过这一项')
        return
    expected = spec.get('properties', {}).get('schema', {}).get('const')
    if expected is None:
        warn('schema.const 缺失，跳过这一项')
        return

    if not MANIFEST_CS.exists():
        warn(f'找不到 {MANIFEST_CS}，跳过这一项')
        return

    text = MANIFEST_CS.read_text(encoding='utf-8', errors='replace')
    m = re.search(r'SupportedSchema\s*=\s*(\d+)', text)
    if not m:
        fail('ModManifest.cs 里没有 SupportedSchema = <整数>，读不出它认识哪个版本')
        return

    actual = int(m.group(1))
    if actual != expected:
        fail(f'契约分裂：mod.schema.json 说 {expected}，ModManifest.cs 说 {actual}')
    else:
        ok(f'两边都是 {actual}')


# ------------------------------------------------- shared string agreement

GAMECHECK_CS = ROOT / 'shared' / 'GameCheck.cs'
COMMUNITY_CS = ROOT / 'shared' / 'Community.cs'


def check_game_exe_names_agree():
    """shared/Community.cs repeats GameExe so the community tools can skip GameCheck.cs.

    GameCheck.cs carries WinForms types; Tonic needs one string out of it, not the file.
    So the name is written twice on purpose, and written-twice things drift. The symptom
    of a drift is not a crash: Tonic says "the game is not here" while the plugin reads
    its config fine, and both are pointed at the same folder. Nobody would connect those
    two facts without this check.
    """
    print('游戏主程序名：Community.cs 与 GameCheck.cs')
    found = {}
    for label, path in (('GameCheck.cs', GAMECHECK_CS), ('Community.cs', COMMUNITY_CS)):
        if not path.exists():
            warn(f'找不到 {path}，跳过这一项')
            return
        text = path.read_text(encoding='utf-8', errors='replace')
        m = re.search(r'const\s+string\s+GameExe\s*=\s*"([^"]*)"', text)
        if not m:
            fail(f'{label} 里没有 GameExe = "名字" 这种写法')
            return
        found[label] = m.group(1)

    if len(set(found.values())) > 1:
        detail = '；'.join(f'{k} 是 {v!r}' for k, v in sorted(found.items()))
        fail(f'游戏主程序名不一致：{detail} —— 改一处忘另一处，社区工具会找不到游戏')
    else:
        ok(f'两处都是 {next(iter(found.values()))!r}')


# ------------------------------------------------------------- manifest values

def validate(node, spec, where):
    """Validate one value against one schema node. Returns True when it passes."""
    before = len(fails)

    if 'const' in spec and node != spec['const']:
        fail(f'{where}：应为 {spec["const"]!r}，实际是 {node!r}')

    if 'enum' in spec and node not in spec['enum']:
        fail(f'{where}：{node!r} 不在允许值 {spec["enum"]} 里')

    t = spec.get('type')
    if t == 'object':
        if not isinstance(node, dict):
            fail(f'{where}：应为对象')
            return False
        for name in spec.get('required', []):
            if name not in node:
                fail(f'{where}：缺少必填字段 {name!r}')
        props = spec.get('properties', {})
        if spec.get('additionalProperties') is False:
            for name in node:
                if name not in props:
                    fail(f'{where}：多出未定义字段 {name!r}')
        for name, value in node.items():
            if name in props:
                validate(value, props[name], f'{where}.{name}')
    elif t == 'string':
        if not isinstance(node, str):
            fail(f'{where}：应为字符串，实际是 {type(node).__name__}')
            return False
        if 'minLength' in spec and len(node) < spec['minLength']:
            fail(f'{where}：长度 {len(node)} 小于 {spec["minLength"]}')
        if 'pattern' in spec and not re.search(spec['pattern'], node):
            fail(f'{where}：{node!r} 不匹配 {spec["pattern"]}')
    elif t == 'integer':
        if not isinstance(node, int) or isinstance(node, bool):
            fail(f'{where}：应为整数')
            return False
    elif t == 'number':
        if not isinstance(node, (int, float)) or isinstance(node, bool):
            fail(f'{where}：应为数字')
            return False
    elif t == 'boolean':
        if not isinstance(node, bool):
            fail(f'{where}：应为布尔值')
            return False
    elif t == 'array':
        if not isinstance(node, list):
            fail(f'{where}：应为数组')
            return False
        item_spec = spec.get('items')
        if item_spec:
            for i, item in enumerate(node):
                validate(item, item_spec, f'{where}[{i}]')

    return len(fails) == before


def check_manifest(path, spec):
    rel = path.relative_to(ROOT)
    try:
        data = json.loads(path.read_text(encoding='utf-8'))
    except Exception as e:
        fail(f'{rel}：不是合法 JSON（{e}）')
        return

    if not validate(data, spec, str(rel).replace('\\', '/')):
        return

    # A rule the schema cannot express: an extension's targets are probed by the
    # host after loading, never written by hand. Hand-writing them is a lie the
    # schema would happily accept, so it is checked here instead.
    if data.get('kind') == 'extension' and data.get('targets'):
        warn(f'{rel}：kind 是 extension 却手写了 targets —— 由宿主探测填入，手写的那份是假的')

    # Ids must be unique across the repository's samples, otherwise a copy-paste
    # template becomes a conflict report the moment two of them are installed.
    moid = data.get('id')
    if moid:
        seen = MANIFEST_IDS.setdefault(moid, [])
        seen.append(str(rel).replace('\\', '/'))


MANIFEST_IDS = {}


def find_manifests():
    found = []
    for name in SEARCH_DIRS:
        base = ROOT / name
        if not base.is_dir():
            continue
        for path in base.rglob('mod.json'):
            if any(part in PRUNE for part in path.parts):
                continue
            found.append(path)
    return sorted(set(found))


def main():
    print('=' * 60)
    print('mod manifest check')
    print('=' * 60)

    spec = check_schema_file()
    print()
    check_schema_integer_agrees(spec)
    print()
    check_game_exe_names_agree()
    print()

    print('仓库里的 mod.json')
    manifests = find_manifests()
    if spec is not None:
        for path in manifests:
            check_manifest(path, spec)
    if not manifests:
        ok('仓库里还没有 mod.json 样本（Syrup 的模板目录建好后会有的）')
    else:
        ok(f'检查了 {len(manifests)} 份')
    print()

    dupes = {k: v for k, v in MANIFEST_IDS.items() if len(v) > 1}
    if dupes:
        for moid, places in sorted(dupes.items()):
            fail(f'id {moid!r} 重复：{"、".join(places)}')
    print()

    print('=' * 60)
    if fails:
        print(f'失败 {len(fails)} 项，警告 {len(warns)} 项')
        return 1
    print(f'全部通过（警告 {len(warns)} 项）')
    return 0


if __name__ == '__main__':
    sys.exit(main())
