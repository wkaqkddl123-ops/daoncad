using System;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.LevelDiffCommands))]

namespace DaonCad.Civil.Alignment
{
    /// <summary>
    /// 단지내 단차(레벨차) 처리 (LVLDIFF).
    /// 인접 구역 두 계획고(EL)의 높이 차를 계산해 현장에 "단차 H=??.??" 로 표기한다.
    /// 단지 다단 설계에서 구역 간 레벨 차를 점검할 때 유용하다.
    /// </summary>
    public sealed class LevelDiffCommands
    {
        [CommandMethod("DAONCAD", "LVLDIFF", CommandFlags.Modal)]
        public void Run()
        {
            const string layer = "DC-단차";
            double textHeight = 2.5;
            TextHorizontalMode hm = TextHorizontalMode.TextCenter;
            TextVerticalMode vm = TextVerticalMode.TextBottom;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, layer, 3);
                int n = 0;
                while (true)
                {
                    var aStr = Acad.GetString("\n구역 A 계획고 EL (끝 = 엔터): ", true)?.Trim();
                    if (string.IsNullOrEmpty(aStr)) break;
                    var bStr = Acad.GetString("구역 B 계획고 EL: ", true)?.Trim();
                    if (string.IsNullOrEmpty(bStr)) break;
                    if (!double.TryParse(aStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                        || !double.TryParse(bStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
                    { Acad.Write("\nEL을 숫자로 입력하세요."); continue; }

                    double diff = Math.Abs(a - b);
                    double mid = (a + b) / 2.0;
                    var pos = Acad.GetPoint("단차 표시 위치 지정: ");
                    if (pos == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                    Acad.AddText(tr, pos.Value + new Vector3d(0, textHeight * 0.4, 0), textHeight,
                        $"H={Acad.Fmt(diff, 2)}  (A {Acad.Fmt(a, 2)} / B {Acad.Fmt(b, 2)})", layer, 0, hm, vm);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                if (n > 0) Acad.Write($"\n단차 {n}개 표기 완료.");
            }
        }
    }
}
