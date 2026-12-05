using System;

namespace BurgerShopModder.Api
{
    /// <summary>
    /// 【对外契约层】
    ///
    /// 在此之前，整个插件是封闭的：public 成员只有两个，其余 271 个全是 internal。
    /// 别的作者想给它加点什么，只有两条路 —— 整份装上，或者不装。
    /// 两条都不好：想改一个参数的人得连金手指一起收下，写自己的 mod 的人则只能去抢同一批游戏方法。
    ///
    /// 这一层只做一件事：把「能做什么」写成类型。
    /// 它必须小、必须稳、必须不引用任何内部实现 —— 一旦这里混进内部类型，
    /// 别人的 dll 就会跟着主 dll 的每次改动一起碎掉，那还不如没有。
    ///
    /// 【版本策略】
    /// 只在「删掉或改签名」时递增 ApiVersion。
    /// 新增成员不算破坏性改动 —— 别人的实现不需要跟着改，因为接口不强制实现新成员
    /// （C# 7.3 没有 default interface method，所以新增成员要用「可选接口」而不是往老接口里塞）。
    /// </summary>
    public static class BurgerShopApi
    {
        /// <summary>
        /// 契约版本。别人加载时用这个判断能不能跟自己对话。
        /// 1 = 最初的版本。
        /// </summary>
        public const int ApiVersion = 1;

        /// <summary>扩展方法能拿到的宿主版本，与插件自己的版本号同源。</summary>
        public const string HostVersion = "1.0.326";
    }

    /// <summary>
    /// 一个外部扩展要实现的东西。
    ///
    /// 加载方式：放在 BepInEx\plugins\ 下的任何 dll，只要里面有一个实现了本接口的公开类型，
    /// 就会被发现并调用 OnLoad。不需要特性、不需要额外的清单文件。
    ///
    /// 【不要在这里做重活】OnLoad 是串行调用的，一个扩展卡住，后面所有扩展都起不来。
    /// 需要长时间准备的东西，请自己起线程，然后在准备好之后通过 host 报告。
    /// </summary>
    public interface IBurgerShopExtension
    {
        /// <summary>
        /// 唯一标识，建议用「作者.名字」的形式，例如 "someone.extra-poses"。
        /// 重复的 Id 会被拒绝加载 —— 那是唯一性检查，不是命名建议。
        /// </summary>
        string Id { get; }

        /// <summary>给人看的名字，出现在日志与面板里。</summary>
        string Name { get; }

        /// <summary>扩展自己的版本。宿主只记录，不解析。</summary>
        string Version { get; }

        /// <summary>
        /// 被宿主加载时调用一次。抛异常会被捕获并记进日志，不会影响其他扩展。
        /// </summary>
        void OnLoad(IBurgerShopHost host);

        /// <summary>
        /// 被卸载时调用。不是每次退出都会走到 —— 游戏被强杀时不会。
        /// 所以不要把「一定要执行」的清理放在这里。
        /// </summary>
        void OnUnload();
    }

    /// <summary>
    /// 宿主提供给扩展的能力。
    ///
    /// 【为什么是接口而不是静态类】
    /// 扩展拿到的应该是「一份能力」，而不是「整个插件」。
    /// 接口能限制住它碰不到内部状态，也能让宿主换实现而不动扩展。
    /// </summary>
    public interface IBurgerShopHost
    {
        /// <summary>契约版本，见 <see cref="BurgerShopApi.ApiVersion"/>。</summary>
        int ApiVersion { get; }

        /// <summary>宿主版本字符串。</summary>
        string HostVersion { get; }

        /// <summary>写一行普通日志。</summary>
        void Log(string message);

        /// <summary>写一行警告。会同时出现在 BepInEx 的控制台与日志文件里。</summary>
        void Warn(string message);

        /// <summary>
        /// 读一份当前状态的快照。
        /// 【为什么是快照而不是引用】内部状态每帧都在变，把引用交出去等于把内部结构变成公开约定。
        /// </summary>
        BurgerShopState GetState();

        /// <summary>
        /// 状态发生变化时触发。参数是变化后的快照。
        /// 【注意】在游戏主线程上触发，处理函数不要做重活。
        /// </summary>
        event Action<BurgerShopState> StateChanged;

        /// <summary>
        /// 注册一段面板绘制代码。宿主会在自己的面板里给它留一块地方。
        /// draw 会在 OnGUI 里被调用，可以自由使用 GUILayout。
        /// 【注意】不要在 draw 里修改状态机的字段 —— 那是内部的东西，走 SetState 那类方法。
        /// </summary>
        void RegisterPanelSection(string sectionId, string title, Action draw);

        /// <summary>撤销一段面板绘制代码。sectionId 不存在时静默返回。</summary>
        void UnregisterPanelSection(string sectionId);
    }

    /// <summary>
    /// 对外可见的状态快照。字段只增不改 —— 改名字等于破坏契约。
    /// 所有百分比都是 0 到 100 之间的数。
    /// </summary>
    public struct BurgerShopState
    {
        /// <summary>绝顶值（%）。</summary>
        public float Ecstasy;

        /// <summary>索取欲（%）。</summary>
        public float DemandUrge;

        /// <summary>是否处于索取 / 榨取模式。</summary>
        public bool DemandMode;

        /// <summary>余韵还剩几次。0 表示没有余韵。</summary>
        public int AfterglowRemaining;

        /// <summary>当前姿势名。空串表示不在任何姿势里。</summary>
        public string Pose;

        /// <summary>连榨链当前已经连了几次。</summary>
        public int ChainCount;
    }
}
