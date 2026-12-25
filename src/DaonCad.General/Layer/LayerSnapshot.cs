using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.General.Layer
{
    /// <summary>
    /// 레이어 끄기·동결·잠금 상태 백업 한 건 (LYSAVE). 도면 안에 저장하므로 도면을 다시 열어도 남는다.
    /// 한 줄에 레이어 하나: 이름 \t 켜짐 \t 동결 \t 잠금 (1/0). 백업하지 않은 상태는 "-".
    /// </summary>
    public sealed class LayerSnapshot
    {
        public string Name;
        public bool HasOn, HasFrozen, HasLocked;
        public List<LayerState> Layers = new List<LayerState>();

        public static LayerSnapshot Take(string name, IEnumerable<LayerState> layers, bool on, bool frozen, bool locked) =>
            new LayerSnapshot { Name = name, HasOn = on, HasFrozen = frozen, HasLocked = locked, Layers = layers.Select(l => l.Clone()).ToList() };

        public string Format()
        {
            var lines = new List<string> { "DAONLBR1" };
            foreach (var l in Layers)
                lines.Add(string.Join("\t", l.Name, Flag(HasOn, l.On), Flag(HasFrozen, l.Frozen), Flag(HasLocked, l.Locked)));
            return string.Join("\n", lines);
        }

        private static string Flag(bool has, bool v) => has ? (v ? "1" : "0") : "-";

        public static LayerSnapshot Parse(string name, string text)
        {
            var s = new LayerSnapshot { Name = name };
            var lines = (text ?? "").Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != "DAONLBR1") return null;
            foreach (var line in lines.Skip(1))
            {
                var f = line.TrimEnd('\r').Split('\t');
                if (f.Length < 4 || f[0].Length == 0) continue;
                var l = new LayerState { Name = f[0] };
                if (f[1] != "-") { s.HasOn = true; l.On = f[1] == "1"; }
                if (f[2] != "-") { s.HasFrozen = true; l.Frozen = f[2] == "1"; }
                if (f[3] != "-") { s.HasLocked = true; l.Locked = f[3] == "1"; }
                s.Layers.Add(l);
            }
            return s;
        }

        /// <summary>
        /// 지금 레이어에 백업 상태를 덮어쓴 결과. 백업 뒤에 생긴 레이어는 그대로 둔다.
        /// 고른 상태(on/frozen/locked)만, 백업에 있는 상태만 되돌린다. 현재 레이어는 동결하지 않는다.
        /// </summary>
        public LayerRules.Result Restore(IEnumerable<LayerState> now, string current, bool on, bool frozen, bool locked)
        {
            var saved = Layers.ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase);
            var res = new LayerRules.Result { Layers = new List<LayerState>() };
            foreach (var cur in now)
            {
                var l = cur.Clone();
                if (saved.TryGetValue(l.Name, out var b))
                {
                    if (on && HasOn) l.On = b.On;
                    if (frozen && HasFrozen)
                    {
                        if (b.Frozen && string.Equals(l.Name, current, StringComparison.OrdinalIgnoreCase)) res.Skipped.Add(l.Name);
                        else l.Frozen = b.Frozen;
                    }
                    if (locked && HasLocked) l.Locked = b.Locked;
                }
                if (l.On != cur.On || l.Frozen != cur.Frozen || l.Locked != cur.Locked) res.Changed.Add(l.Name);
                res.Layers.Add(l);
            }
            return res;
        }
    }
}
