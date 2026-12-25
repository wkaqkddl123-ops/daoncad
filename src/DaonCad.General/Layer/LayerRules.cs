using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.General.Layer
{
    /// <summary>레이어 하나의 상태 (도면과 무관한 순수 값 — 계산 검사용)</summary>
    public sealed class LayerState
    {
        public string Name;
        public bool On = true, Frozen, Locked, Plot = true;

        public LayerState Clone() => (LayerState)MemberwiseClone();
        public bool IsXref => Name.IndexOf('|') > 0;
        /// <summary>외부참조 레이어의 참조 이름 ("도면A|벽" → "도면A")</summary>
        public string XrefName => IsXref ? Name.Substring(0, Name.IndexOf('|')) : null;
        public override string ToString() => Name;
    }

    public enum LayerOp
    {
        Off, OnAll, Isolate, OnlyFrozen, OnlyFrozenOrOff, OnlyOff, OnlyPlot, OnlyNoPlot,
        Freeze, FreezeOthers, ThawAll, Lock, LockAll, LockOthers, Unlock, UnlockAll, NoPlot, Plot,
    }

    /// <summary>
    /// 레이어 켜기·끄기·동결·잠금·플롯 규칙. 대상(targets)은 선택한 객체의 레이어 이름.
    /// 현재 레이어는 동결할 수 없으므로 동결 대상이면 건너뛰고(Skipped) 알린다.
    /// 보이는 레이어만 남기는 명령은 현재 레이어가 꺼지면 남는 레이어 중 하나를 현재로 바꾼다(NewCurrent).
    /// </summary>
    public static class LayerRules
    {
        public sealed class Result
        {
            public List<LayerState> Layers;
            public List<string> Changed = new List<string>();
            public List<string> Skipped = new List<string>();
            public string NewCurrent;
        }

        public static Result Apply(IEnumerable<LayerState> layers, string current, LayerOp op, ICollection<string> targets = null)
        {
            var set = new HashSet<string>(targets ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var res = new Result { Layers = layers.Select(l => l.Clone()).ToList() };
            bool In(LayerState l) => set.Contains(l.Name);

            foreach (var l in res.Layers)
            {
                var before = l.Clone();
                bool isCurrent = string.Equals(l.Name, current, StringComparison.OrdinalIgnoreCase);
                switch (op)
                {
                    case LayerOp.Off: if (In(l)) l.On = false; break;
                    case LayerOp.OnAll: l.On = true; break;
                    case LayerOp.Isolate: l.On = In(l); if (In(l)) l.Frozen = false; break;
                    case LayerOp.OnlyFrozen: ShowOnly(l, before.Frozen); break;
                    case LayerOp.OnlyFrozenOrOff: ShowOnly(l, before.Frozen || !before.On); break;
                    case LayerOp.OnlyOff: ShowOnly(l, !before.On && !before.Frozen); break;
                    case LayerOp.OnlyPlot: ShowOnly(l, before.Plot); break;
                    case LayerOp.OnlyNoPlot: ShowOnly(l, !before.Plot); break;
                    case LayerOp.Freeze:
                        if (In(l)) { if (isCurrent) res.Skipped.Add(l.Name); else l.Frozen = true; }
                        break;
                    case LayerOp.FreezeOthers:
                        if (In(l)) l.Frozen = false;
                        else if (isCurrent) res.Skipped.Add(l.Name);
                        else l.Frozen = true;
                        break;
                    case LayerOp.ThawAll: l.Frozen = false; break;
                    case LayerOp.Lock: if (In(l)) l.Locked = true; break;
                    case LayerOp.LockAll: l.Locked = true; break;
                    case LayerOp.LockOthers: l.Locked = !In(l); break;
                    case LayerOp.Unlock: if (In(l)) l.Locked = false; break;
                    case LayerOp.UnlockAll: l.Locked = false; break;
                    case LayerOp.NoPlot: if (In(l)) l.Plot = false; break;
                    case LayerOp.Plot: if (In(l)) l.Plot = true; break;
                }
                if (l.On != before.On || l.Frozen != before.Frozen || l.Locked != before.Locked || l.Plot != before.Plot)
                    res.Changed.Add(l.Name);
            }

            // 현재 레이어가 안 보이게 됐으면 보이는 레이어로 현재를 옮긴다 (대상 우선)
            var cur = res.Layers.FirstOrDefault(l => string.Equals(l.Name, current, StringComparison.OrdinalIgnoreCase));
            if (cur != null && (!cur.On || cur.Frozen) && HidesOthers(op))
            {
                var visible = res.Layers.Where(l => l.On && !l.Frozen).ToList();
                var pick = visible.FirstOrDefault(In) ?? visible.FirstOrDefault(l => !l.IsXref);
                if (pick != null) res.NewCurrent = pick.Name;
            }
            return res;
        }

        private static bool HidesOthers(LayerOp op) =>
            op == LayerOp.Isolate || op == LayerOp.OnlyFrozen || op == LayerOp.OnlyFrozenOrOff ||
            op == LayerOp.OnlyOff || op == LayerOp.OnlyPlot || op == LayerOp.OnlyNoPlot;

        /// <summary>조건에 맞는 레이어만 보이게: 맞으면 켜고 동결 해제, 아니면 끈다</summary>
        private static void ShowOnly(LayerState l, bool show)
        {
            l.On = show;
            if (show) l.Frozen = false;
        }

        /// <summary>
        /// 이름 조건: *, ?가 있으면 와일드카드(전체 일치), 없으면 "포함". 쉼표로 여러 조건. 대소문자 무시.
        /// </summary>
        public static bool NameMatches(string name, string pattern)
        {
            foreach (var raw in (pattern ?? "").Split(','))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                if (p.IndexOf('*') >= 0 || p.IndexOf('?') >= 0)
                {
                    var rx = "^" + Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
                    if (Regex.IsMatch(name, rx, RegexOptions.IgnoreCase)) return true;
                }
                else if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>외부참조별 레이어 상태 요약: 모두 켜짐 / 일부 꺼짐 / 모두 꺼짐</summary>
        public static string XrefSummary(IEnumerable<LayerState> layers, string xref)
        {
            var mine = layers.Where(l => string.Equals(l.XrefName, xref, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mine.Count == 0) return "레이어 없음";
            int on = mine.Count(l => l.On);
            return on == mine.Count ? "모두 켜짐" : on == 0 ? "모두 꺼짐" : "일부 꺼짐";
        }
    }
}
