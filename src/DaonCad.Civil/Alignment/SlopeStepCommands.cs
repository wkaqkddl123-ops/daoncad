using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.SlopeStepCommands))]

namespace DaonCad.Civil.Alignment
{
    /// <summary>
    /// 다단 구배·소단 경사면 계획고 (ELSTEP).
    /// 기준선(폴리선·선)을 따라 구간별로 길이와 경사(1:N 또는 %)를 주고,
    /// 경사가 중간에 바뀌는 '다단' 구배와 소단(수평 스텝)을 고려해 계획고(EL)를 순차 계산한다.
    ///
    /// 구간 입력 예 : "18.0,1:3 ; 12.0,2* ; 8.0,S ; 20.0,1:5"
    ///   - "1:3" 폭 3에 높이 1        - "2*" 2% 경사       - "S" 소단(수평)
    /// 구간마다 기준선상 일정 길이만큼 떨어진 지점에 계산된 계획고 문자를 표기한다.
    /// </summary>
    public sealed class SlopeStepCommands
    {
        [CommandMethod("DAONCAD", "ELSTEP", CommandFlags.Modal)]
        public void Run()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var o = new PromptEntityOptions("\n기준선(폴리선·선) 선택: ");
                o.SetRejectMessage("\n선(폴리선·선)을 선택하세요.");
                o.AddAllowedClass(typeof(Curve), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                var line = tr.GetObject(r.ObjectId, OpenMode.ForRead) as Curve;
                if (line == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                double startEl;
                var elStr = Acad.GetString("기준점 계획고 EL: ", true)?.Trim();
                if (!double.TryParse(elStr, NumberStyles.Float, CultureInfo.InvariantCulture, out startEl)) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                var segStr = Acad.GetString("구간 입력 [길이,경사(1:N 또는 %); ... S=소단] (예: 18,1:3;12,2*;8,S;20,1:5): ", true)?.Trim();
                if (string.IsNullOrEmpty(segStr)) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                var segs = Parse(segStr);
                if (segs.Count == 0) { Acad.Write("\n구간을 읽지 못했습니다."); global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                var bp = Acad.GetPoint("기준점 지정 (선 위): ");
                if (bp == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                var onLine = line.GetClosestPointTo(bp.Value, false);
                double db = line.GetDistAtPoint(onLine);

                var layer = "DC-계획고";
                Acad.EnsureLayer(tr, layer, 2);
                double total = onLine.DistanceTo(bp.Value);
                if (total >= 1e-6) Acad.Write("\n기준점이 선에서 약간 벗어나 있습니다 (선 위 투영점 기준).");

                int n = 0;
                double lineLen = line.GetDistanceAtParameter(line.EndParam);
                foreach (var st in StepEls(startEl, db, segs))
                {
                    if (st.dist > lineLen) { Acad.Write($"\n구간 {st.label}: 선 길이 범위를 벗어나 그만둡니다."); break; }
                    var pt = line.GetPointAtDist(st.dist);
                    Acad.AddText(tr, pt + new Vector3d(0, 0.3, 0), 2.5, Acad.Fmt(st.el, 2), layer, 0,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n경사면 계획고 {n}개 표기 — 시작 {startEl.ToString("F2", CultureInfo.InvariantCulture)}");
            }
        }

        public sealed class Seg
        {
            public double len;
            public double slope;
            public string label;
        }

        /// <summary>
        /// 다단 구배 누적 계획고. 기준 계획고 startEl, 기준점의 선상 누가거리 startDist에서 시작해
        /// 구간마다 el += len×slope(소단 slope=0 → 수평), 각 구간 끝점의 (선상거리, EL)을 반환한다.
        /// </summary>
        public static List<(double dist, double el, string label)> StepEls(double startEl, double startDist, IList<Seg> segs)
        {
            var r = new List<(double, double, string)>();
            double el = startEl, dist = startDist;
            foreach (var s in segs)
            {
                dist += s.len;
                el += s.len * s.slope;   // 소단 slope=0 → 수평
                r.Add((dist, el, s.label));
            }
            return r;
        }

        public static List<Seg> Parse(string input)
        {
            var list = new List<Seg>();
            foreach (var part in input.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part.Trim();
                if (p.Length == 0) continue;
                var kv = p.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (kv.Length < 2) continue;
                if (!double.TryParse(kv[0].Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out double len)) continue;
                var slope = ParseSlope(kv[1]);
                if (slope == null) continue;
                list.Add(new Seg { len = len, slope = slope.Value, label = kv[1] });
            }
            return list;
        }

        /// <summary>"1:3"→0.333.. (고저/폭, 일반 H:W 허용)  "2*"→0.02  "S"→0(소단, 수평)</summary>
        public static double? ParseSlope(string t)
        {
            t = t.Trim();
            if (t.Equals("S", StringComparison.OrdinalIgnoreCase)) return 0;
            if (t.EndsWith("*") && double.TryParse(t.TrimEnd('*').Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                return pct / 100.0;
            var c = t.Split(':');
            if (c.Length == 2 && double.TryParse(c[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double hi)
                && double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double wid) && Math.Abs(wid) > 1e-12)
                return hi / wid;
            return null;
        }
    }
}
