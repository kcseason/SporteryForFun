using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SporteryForFun
{
    // 订阅取数单元：一场比赛在本地的“日期 + 主客队名”，用于绑定球米宝比赛 id。
    /// <summary>
    /// 订阅项：一场比赛在本地的“日期（yyyy-MM-dd）+ 主客队名”，用于绑定单场接口所需的比赛 id。
    /// </summary>
    public sealed class ScoreSubscriptionItem
    {
        // 比赛日期（yyyy-MM-dd），用于请求当日单场接口。
        public string Date { get; set; } = "";
        // 主队名（本地/足彩口径，绑定与匹配时使用）。
        public string Home { get; set; } = "";
        // 客队名（本地/足彩口径，绑定与匹配时使用）。
        public string Away { get; set; } = "";
    }

    // 单场变化项：比分或进程发生变化时，从后台线程带到 UI 线程。
    /// <summary>
    /// 单场变化项：仅在比分或进程确实发生变化时产生，供界面层写回模型。
    /// </summary>
    public sealed class ScoreChangeItem
    {
        // 主队名（本地口径），用于在界面层按队名匹配到具体场次。
        public string Home { get; set; } = "";
        // 客队名（本地口径）。
        public string Away { get; set; } = "";
        // 最新的主队比分。
        public int HomeScore { get; set; }
        // 最新的客队比分。
        public int AwayScore { get; set; }
        // 最新的比赛进程文本。
        public string Period { get; set; } = "";
    }

    // 一批变化结果：一次取数中发现变化的全部场次。
    /// <summary>
    /// 一批变化结果：一次取数中发生变化的所有场次，交给界面层统一刷新。
    /// </summary>
    public sealed class ScoreBatch
    {
        // 所属的选号记录 Id；界面层据此丢弃已切走记录的变化。
        public long HistoryId { get; set; }
        // 本次发生变化的场次集合。
        public List<ScoreChangeItem> Items { get; } = new List<ScoreChangeItem>();
    }

    // 比分订阅中心：订阅注册 + 自适应调度 + 按场取数 + 变化才通知。
    /// <summary>
    /// 比分订阅中心：取代原先“每 1 分钟拉取整日列表（约 798KB）的盲轮询”。四层职责：
    ///   1) 订阅注册——打开某条“进行中”记录时订阅，切走/完赛/进入编辑时注销；
    ///   2) 自适应调度——只在比赛时段内活跃（时段内约 8 秒一次，时段外不发任何请求）；
    ///   3) 按场取数——首次用整日列表绑定比赛 id，之后只拉单场接口（约 0.57KB）；
    ///   4) 变化才通知——比对更新时间、比分与进程，没有变化就不触发界面刷新。
    /// 单实例可反复 Subscribe / Unsubscribe；订阅数为 0 时定时器休眠，不产生任何网络请求。
    /// </summary>
    public sealed class ScoreSubscriptionHub : IDisposable
    {
        // 比赛时段内的取数间隔（毫秒）：约 8 秒一次。
        private const int ActiveIntervalMs = 8000;
        // 时段外的休眠间隔（毫秒）：此时不会发起任何网络请求。
        private const int IdleIntervalMs = 60000;
        // 连续失败时的最大退避间隔（毫秒）。
        private const int MaxBackoffMs = 60000;

        // 比分发生变化时触发；参数为本次变化的批次（可能来自后台线程，界面层需自行切回 UI 线程）。
        public event Action<ScoreBatch> ScoreChanged;

        // 内部跟踪单元：一场比赛的绑定状态与上次取到的值。
        private sealed class Tracked
        {
            public string Date = "";
            public string Home = "";
            public string Away = "";
            public int QiubaoId;            // 0 表示尚未绑定
            public string LastUpdate = "";
            public int LastHomeScore = -1;
            public int LastAwayScore = -1;
            public string LastPeriod = "";
            public bool Finished;
            public bool HasBaseline;        // 是否已取到过第一份数据
        }

        // 保护订阅列表与时段字段的同步根。
        private readonly object _gate = new object();
        // 当前订阅的场次。
        private readonly List<Tracked> _tracked = new List<Tracked>();
        // 当前订阅所属的记录 Id。
        private long _historyId;
        // 订阅时段起止：时段外不发起请求。
        private DateTime _windowStart = DateTime.MaxValue;
        private DateTime _windowEnd = DateTime.MinValue;
        // 调度定时器（单次触发，每轮取数后再重新排定）。
        private System.Threading.Timer _timer;
        // 防止上一轮尚未结束时重入。
        private int _tickRunning;
        // 连续失败次数，用于退避。
        private int _failCount;

        // 订阅（或切换订阅目标）：覆盖旧订阅内容，并在比赛时段内立即取一轮。
        /// <summary>
        /// 注册/更新订阅。historyId 用于回调时核对是否仍是当前记录；
        /// 时段由调用方按各场开球时刻计算；订阅后立即取一轮，不必等下一个调度周期。
        /// </summary>
        public void Subscribe(long historyId, DateTime windowStart, DateTime windowEnd, IEnumerable<ScoreSubscriptionItem> items)
        {
            lock (_gate)
            {
                _historyId = historyId;
                _windowStart = windowStart;
                _windowEnd = windowEnd;
                _failCount = 0;
                _tracked.Clear();
                if (items != null)
                {
                    foreach (var it in items)
                    {
                        if (it == null || string.IsNullOrEmpty(it.Date)) continue;
                        _tracked.Add(new Tracked { Date = it.Date, Home = it.Home ?? "", Away = it.Away ?? "" });
                    }
                }
            }

            EnsureTimer();
            _ = TickAsync();       // 订阅后立即取一轮
        }

        // 注销订阅：清空订阅内容并让定时器休眠。
        /// <summary>
        /// 注销订阅：立即停止后续取数，此后不再产生任何网络请求。
        /// </summary>
        public void Unsubscribe()
        {
            lock (_gate) { _tracked.Clear(); }
            Reschedule(Timeout.Infinite);
        }

        // 释放定时器资源。
        public void Dispose()
        {
            lock (_gate) { _tracked.Clear(); }
            _timer?.Dispose();
            _timer = null;
        }

        // 惰性创建定时器（只创建，不立即启动）。
        private void EnsureTimer()
        {
            if (_timer == null)
                _timer = new System.Threading.Timer(_ => _ = TickAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }

        // 重新排定下一次触发时刻。
        private void Reschedule(int dueTimeMs)
        {
            try { _timer?.Change(dueTimeMs, Timeout.Infinite); }
            catch (ObjectDisposedException) { /* 已释放，忽略 */ }
        }

        // 一次取数：按场拉取单场比分，比对变化后通知界面层，并按当前状态排定下一次。
        private async Task TickAsync()
        {
            if (Interlocked.CompareExchange(ref _tickRunning, 1, 0) != 0) return;   // 上一轮未结束，直接跳过
            try
            {
                if (_timer == null) return;   // 已释放

                List<Tracked> items;
                long hid;
                lock (_gate)
                {
                    if (_tracked.Count == 0) { Reschedule(Timeout.Infinite); return; }

                    DateTime now = DateTime.Now;
                    if (now < _windowStart || now > _windowEnd)
                    {
                        // 不在比赛时段：睡到下一轮再判断，期间不发起任何请求
                        Reschedule(IdleIntervalMs);
                        return;
                    }

                    items = _tracked.ToList();
                    hid = _historyId;
                }

                var batch = new ScoreBatch { HistoryId = hid };
                foreach (var t in items)
                {
                    if (t.Finished) continue;                 // 已完赛的场次不再取数
                    if (t.QiubaoId <= 0) await BindAsync(t);  // 首次使用整日列表绑定 id
                    if (t.QiubaoId <= 0) continue;            // 绑定失败则本轮跳过，下一轮再试

                    MatchDataService.QiubaoSnapshot snap = await MatchDataService.FetchQiubaoMatchAsync(t.Date, t.QiubaoId);
                    if (snap == null || snap.HomeScore < 0 || snap.AwayScore < 0) continue;

                    bool changed = !t.HasBaseline
                                || snap.Update != t.LastUpdate
                                || snap.HomeScore != t.LastHomeScore
                                || snap.AwayScore != t.LastAwayScore
                                || snap.PeriodCn != t.LastPeriod;

                    t.HasBaseline = true;
                    t.LastUpdate = snap.Update;
                    t.LastHomeScore = snap.HomeScore;
                    t.LastAwayScore = snap.AwayScore;
                    t.LastPeriod = snap.PeriodCn;
                    t.Finished = snap.PeriodCn.Contains("完") || snap.State == "3";

                    if (changed)
                    {
                        batch.Items.Add(new ScoreChangeItem
                        {
                            Home = t.Home,
                            Away = t.Away,
                            HomeScore = snap.HomeScore,
                            AwayScore = snap.AwayScore,
                            Period = snap.PeriodCn
                        });
                    }
                }

                _failCount = 0;
                Reschedule(ActiveIntervalMs);

                if (batch.Items.Count > 0)
                    ScoreChanged?.Invoke(batch);
            }
            catch (Exception ex)
            {
                // 网络异常按 8→16→32→60（上限）秒退避，避免无效请求打满
                _failCount++;
                int backoff = ActiveIntervalMs * (1 << Math.Min(_failCount, 3));
                if (backoff > MaxBackoffMs) backoff = MaxBackoffMs;
                Reschedule(backoff);
                System.Diagnostics.Debug.WriteLine($"订阅取数失败: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _tickRunning, 0);
            }
        }

        // 首次绑定：用当日整日列表把“主客队名”匹配到球米宝比赛 id。
        private static async Task BindAsync(Tracked t)
        {
            List<MatchDataService.QiubaoIndexItem> index = await MatchDataService.GetQiubaoIndexAsync(t.Date);
            if (index == null || index.Count == 0) return;

            // 队名匹配沿用界面层的口径：第三方名在前、本地名在后
            var hit = index.FirstOrDefault(x =>
                MatchDataService.IsTeamNameMatch(x.Home, t.Home) &&
                MatchDataService.IsTeamNameMatch(x.Away, t.Away));

            if (hit != null) t.QiubaoId = hit.Id;
        }
    }
}
