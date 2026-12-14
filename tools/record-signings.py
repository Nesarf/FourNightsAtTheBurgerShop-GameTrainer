#!/usr/bin/env python3
"""把签名台账里某个版本的记录并进仓库的 SIGNINGS.ndjson。

【为什么要有这个脚本】
签名器写它自己那份台账（在签名材料目录里），仓库里的这份是给人看的公开记录。
两份各长各的，于是每次发版都要有人手工把新记录抄过来 —— v1.0.330 抄过，
v1.0.331 抄过，v1.0.332 又抄了一次。抄漏一次不会报错，只会在某天变成
「这个文件是谁签的」这个问题没有答案。

【它做什么】
从签名器台账里挑出 note 以 `v<版本>:` 开头的记录，把仓库台账里还没有的那些
追加进去，并接上 prev 链。已经记过的不会重复追加，所以可以反复跑。

【用法】
    python tools/record-signings.py 1.0.333 --from <签名器台账.ndjson>

`--from` 是必填的：签名材料在本机的哪个目录，只有调用者知道，
把它写进脚本就等于把一台机器的目录布局钉进仓库。
"""

import argparse
import hashlib
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
DEFAULT_LEDGER = os.path.join(ROOT, 'SIGNINGS.ndjson')


def load_rows(path):
    """读 ndjson。开头那几行 # 注释是在说明这份台账记的是什么，不是记录。"""
    rows = []
    with open(path, encoding='utf-8', errors='replace') as f:
        for n, line in enumerate(f, 1):
            line = line.strip()
            if not line or line.startswith('#'):
                continue
            try:
                rows.append(json.loads(line))
            except ValueError as e:
                sys.exit('%s 第 %d 行不是合法 JSON：%s' % (path, n, e))
    return rows


def main():
    ap = argparse.ArgumentParser(description='把某个版本的签名记录并进仓库台账')
    ap.add_argument('version', help='版本号，例如 1.0.333')
    ap.add_argument('--from', dest='source', required=True,
                    help='签名器写的那份台账（smyt-signings.ndjson）')
    ap.add_argument('--dist', default=os.path.join(ROOT, 'dist'),
                    help='产物目录，用来核对台账里的 sha256（默认 <工程>/dist）')
    ap.add_argument('--ledger', default=DEFAULT_LEDGER,
                    help='要写的仓库台账（默认 <工程>/SIGNINGS.ndjson）；给别的路径是为了能拿副本试')
    ap.add_argument('--dry-run', action='store_true', help='只说会追加什么，不写文件')
    args = ap.parse_args()

    if not os.path.exists(args.source):
        sys.exit('找不到签名台账：%s' % args.source)
    if not os.path.exists(args.ledger):
        sys.exit('找不到仓库台账：%s' % args.ledger)

    prefix = 'v' + args.version + ':'
    batch = [r for r in load_rows(args.source) if str(r.get('note', '')).startswith(prefix)]
    if not batch:
        sys.exit('签名台账里没有 %s 开头的记录 —— 先确认版本号，或者确认那份台账是不是对的' % prefix)

    with open(args.ledger, 'rb') as f:
        raw = f.read()
    eol = '\r\n' if raw.endswith(b'\r\n') else '\n'
    have = set()
    for r in load_rows(args.ledger):
        have.add((r.get('name', ''), r.get('sha256_signed', '')))

    prev = json.loads(raw.decode('utf-8', 'replace').splitlines()[-1])['sha256_signed']
    todo = []
    for r in batch:
        if (r.get('name', ''), r.get('sha256_signed', '')) in have:
            continue
        disk = os.path.join(args.dist, r['name'])
        if os.path.exists(disk):
            actual = hashlib.sha256(open(disk, 'rb').read()).hexdigest().upper()
            if actual != r['sha256_signed'].upper():
                sys.exit('%s 在盘上的哈希与台账不符，先查清楚再记' % r['name'])
        todo.append(r)

    print('签名台账里属于 %s 的记录：%d 条' % (args.version, len(batch)))
    print('仓库台账里还没有的：%d 条' % len(todo))
    if not todo:
        print('已经都记过了，什么都没写')
        return

    out = []
    for r in todo:
        out.append({
            't': r['t'],
            'file': r['name'],
            'name': r['name'],
            'size': r['size'],
            'sha256_signed': r['sha256_signed'],
            'sha256_unsigned': r['sha256_unsigned'],
            'signer': r['signer'],
            'thumbprint': r['thumbprint'],
            'timestamped': r['timestamped'],
            'tsa': r['tsa'],
            'note': r['note'],
            'prev': prev,
        })
        prev = r['sha256_signed']
        print('  追加 %-46s %10d' % (r['name'], r['size']))

    if args.dry_run:
        print('（dry-run，没有写文件）')
        return

    with open(args.ledger, 'a', encoding='utf-8', newline='') as f:
        for r in out:
            f.write(json.dumps(r, ensure_ascii=False) + eol)
    print('写好了：%s（追加 %d 条）' % (args.ledger, len(out)))


if __name__ == '__main__':
    main()
