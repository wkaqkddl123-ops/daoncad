using System;
using System.Collections.Generic;
using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    public enum ThinMode
    {
        [Label("줄이지 않음")] None,
        [Label("격자 간소화")] Grid,
        [Label("N개마다 1개")] EveryN,
    }

    public enum GridPick
    {
        [Label("최저점 (지면에 유리)")] Lowest,
        [Label("평균 높이")] Average,
        [Label("최고점")] Highest,
        [Label("격자 중심에 가장 가까운 점")] Center,
    }

    /// <summary>
    /// 점 줄이기. 격자 간소화는 셀(cell×cell)마다 점 하나만 남긴다.
    /// 드론 점군은 수백만 점이라 그대로 넣으면 도면이 무거워지므로, 보통 0.5~2m 격자 최저점을 쓴다.
    /// </summary>
    public sealed class PointThinner
    {
        private readonly ThinMode _mode;
        private readonly double _cell;
        private readonly GridPick _pick;
        private readonly int _every;

        private readonly Dictionary<long, Acc> _cells = new Dictionary<long, Acc>(new CellKeyComparer());
        private readonly List<SurveyPoint> _kept = new List<SurveyPoint>();
        private long _seen;
        private bool _hasOrigin;
        private double _x0, _y0;

        /// <summary>
        /// 격자 번호(ix, iy)를 합친 키의 해시. 기본 long 해시(상위 ^ 하위)는 ix ^ iy가 되어 격자에서 충돌이 몰린다.
        /// </summary>
        private sealed class CellKeyComparer : IEqualityComparer<long>
        {
            public bool Equals(long a, long b) => a == b;
            public int GetHashCode(long k) => (int)((ulong)(k * unchecked((long)0x9E3779B97F4A7C15)) >> 32);
        }

        private sealed class Acc
        {
            public SurveyPoint P;
            public double Sx, Sy, Sz, Best;
            public int N;
        }

        public PointThinner(ThinMode mode, double cell, GridPick pick, int every)
        {
            _mode = mode;
            _cell = cell > 0 ? cell : 1;
            _pick = pick;
            _every = Math.Max(1, every);
        }

        public long Seen => _seen;

        public void Add(SurveyPoint p)
        {
            _seen++;
            switch (_mode)
            {
                case ThinMode.None:
                    _kept.Add(p);
                    return;
                case ThinMode.EveryN:
                    if ((_seen - 1) % _every == 0) _kept.Add(p);
                    return;
            }

            if (!_hasOrigin) { _x0 = Math.Floor(p.X); _y0 = Math.Floor(p.Y); _hasOrigin = true; }
            long ix = (long)Math.Floor((p.X - _x0) / _cell), iy = (long)Math.Floor((p.Y - _y0) / _cell);
            long key = (ix << 32) ^ (iy & 0xFFFFFFFFL);

            if (!_cells.TryGetValue(key, out var a))
            {
                a = new Acc { P = p, Best = Score(p, ix, iy) };
                _cells[key] = a;
            }
            else
            {
                double sc = Score(p, ix, iy);
                if (sc < a.Best) { a.P = p; a.Best = sc; }
            }
            a.Sx += p.X; a.Sy += p.Y; a.Sz += p.Z; a.N++;
        }

        /// <summary>작을수록 남길 점</summary>
        private double Score(SurveyPoint p, long ix, long iy)
        {
            switch (_pick)
            {
                case GridPick.Lowest: return p.Z;
                case GridPick.Highest: return -p.Z;
                case GridPick.Center:
                    double cx = _x0 + (ix + 0.5) * _cell, cy = _y0 + (iy + 0.5) * _cell;
                    return (p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy);
                default: return 0;
            }
        }

        public List<SurveyPoint> Result()
        {
            if (_mode != ThinMode.Grid) return _kept;
            var res = new List<SurveyPoint>(_cells.Count);
            foreach (var a in _cells.Values)
            {
                if (_pick == GridPick.Average)
                {
                    var p = a.P;
                    p.X = a.Sx / a.N; p.Y = a.Sy / a.N; p.Z = a.Sz / a.N;
                    res.Add(p);
                }
                else res.Add(a.P);
            }
            return res;
        }
    }
}
