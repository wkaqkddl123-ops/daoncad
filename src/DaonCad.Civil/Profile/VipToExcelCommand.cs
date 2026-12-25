using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.VipToExcelCommand))]

namespace DaonCad.Civil
{
    public enum VipPickMethod
    {
        [Label("폴리선 선택")] Polyline,
        [Label("각 VIP 점 지정")] Points,
    }

    public enum StationExport
    {
        [Label("거리")] Distance,
        [Label("0+0 측점 형식")] Station,
    }

    public sealed class VipToExcelSettings : ProfileBaseSettings
    {
        [Setting("VIP 선택 방법", "VIP 선택 방법", Order = -10, Radio = true)]
        public VipPickMethod Method { get; set; } = VipPickMethod.Polyline;

        [Setting("내보낼 측점 형식", "내보낼 측점 형식", Order = 10, Radio = true)]
        public StationExport Export { get; set; } = StationExport.Distance;

        [Setting("엑셀 시트 선택 기능 사용", "내보낼 측점 형식", Order = 10)]
        public bool UseSheetSelect { get; set; }

        public VipToExcelSettings() { HScale = 1200; }
    }

    /// <summary>PFI VIP 측점, 계획고 엑셀로 — 도면의 VIP 점들의 측점과 EL을 계산해 엑셀로 보낸다.</summary>
    public sealed class VipToExcelCommand
    {
        private const string Code = "PFI";

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<VipToExcelSettings>(Code);
            if (SettingsDialog.Show(Code, "VIP 측점, 계획고 엑셀로", "종단의 VIP 측점과 계획고를 엑셀로 내보냅니다. 첫 VIP가 시작 거리입니다.", s,
                    new[] { new DialogAction("go", "내보내기") }) == null) return;

            var frame = new ProfileFrame(s.HScale, s.VScale);
            if (!frame.AskElReference()) return;

            List<Point2d> pts;
            if (s.Method == VipPickMethod.Polyline)
            {
                var id = Acad.PickCurve("VIP 계획선(폴리선) 선택: ");
                if (id.IsNull) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    pts = CurveTools.Vertices((Curve)tr.GetObject(id, OpenMode.ForRead), tr);
            }
            else
            {
                pts = new List<Point2d>();
                Point3d? last = null;
                while (true)
                {
                    var p = Acad.GetPoint(pts.Count == 0 ? "내보낼 VIP 점 지정 (시점부터 순서대로): " : "다음 VIP 점 지정 (끝내려면 엔터): ", last);
                    if (p == null) break;
                    pts.Add(new Point2d(p.Value.X, p.Value.Y));
                    last = p;
                }
            }
            if (pts.Count == 0) return;

            frame.OriginX = pts[0].X;
            frame.OriginSta = s.StartDist();

            var rows = new object[pts.Count + 1, 3];
            rows[0, 0] = "VIP"; rows[0, 1] = s.Export == StationExport.Distance ? "거리" : "측점"; rows[0, 2] = "계획고";
            for (int i = 0; i < pts.Count; i++)
            {
                double sta = frame.Sta(pts[i].X), el = frame.El(pts[i].Y);
                rows[i + 1, 0] = i == 0 ? "BP" : i == pts.Count - 1 ? "EP" : "VIP" + i;
                rows[i + 1, 1] = s.Export == StationExport.Distance ? (object)Math.Round(sta, 3) : s.Sta(sta, prefix: false);
                rows[i + 1, 2] = Math.Round(el, s.Decimals);
                Acad.Write($"\n{rows[i + 1, 0],-5} {s.Sta(sta)}  EL={Acad.Fmt(el, s.Decimals)}");
            }

            if (Acad.IsConsole) return;
            var app = ExcelLink.GetExcel(true);
            if (app == null) return;
            if (s.UseSheetSelect && !ExcelLink.ChooseSheet(app)) return;
            ExcelLink.Write(app.ActiveCell, rows);
            ExcelLink.BackToCad();
            Acad.Write($"\nVIP {pts.Count}개를 엑셀 활성 셀부터 기록했습니다.");
        }
    }
}
