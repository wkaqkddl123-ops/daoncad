using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.General.Dm
{
    public enum DmScaleBy { [Label("간격 × 배수")] Mul, [Label("간격 × 문자 높이 (치수 문자가 이 높이)")] TextHeight }

    /// <summary>치수 작성 공통 설정: 스타일·레이어·간격·전체 축척</summary>
    public class DmDrawSettings
    {
        [Setting("치수 스타일 (비우면 현재)", "스타일·레이어")] public string Style { get; set; } = "";
        [Setting("레이어 (비우면 현재)", "스타일·레이어", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("간격 1: 보조선 길이 (원점 ~ 치수선)", "간격")] public double Gap1 { get; set; } = 10;
        [Setting("간격 2: 치수 줄 사이", "간격")] public double Gap2 { get; set; } = 7;
        [Setting("간격 3: 원점에서 띄우기", "간격")] public double Gap3 { get; set; } = 1;
        [Setting("간격 3은 치수 스타일 값 (DIMEXO)", "간격")] public bool StyleExo { get; set; } = true;
        [Setting("전체 축척", "전체 축척", Column = 1, Radio = true)] public DmScaleBy ScaleBy { get; set; } = DmScaleBy.Mul;
        [Setting("배수", "전체 축척", Column = 1)] public double Mul { get; set; } = 1;
        [Setting("× 치수 DIMSCALE", "전체 축척", Column = 1)] public bool TimesDimscale { get; set; } = true;
        [Setting("배수대로 치수 축척도 바꾸기", "전체 축척", Column = 1)] public bool ScaleDims { get; set; }
        [Setting("치수 문자 높이", "전체 축척", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
    }

    /// <summary>치수 만들기 공용</summary>
    internal sealed class DmDraw
    {
        private readonly Transaction _tr;
        private readonly DmDrawSettings _s;
        public readonly ObjectId Style;
        public readonly DimStyleTableRecord StyleRec;
        public readonly List<ObjectId> Made = new List<ObjectId>();

        public DmDraw(Transaction tr, DmDrawSettings s)
        {
            _tr = tr; _s = s ?? new DmDrawSettings();
            var db = Acad.Db;
            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            Style = !string.IsNullOrWhiteSpace(_s.Style) && dst.Has(_s.Style.Trim()) ? dst[_s.Style.Trim()] : db.Dimstyle;
            StyleRec = (DimStyleTableRecord)tr.GetObject(Style, OpenMode.ForRead);
        }

        /// <summary>간격에 곱할 값 (전체 축척)</summary>
        public double K => _s.ScaleBy == DmScaleBy.TextHeight ? Math.Max(_s.TextHeight, 1e-9)
            : (_s.Mul > 0 ? _s.Mul : 1) * (_s.TimesDimscale ? (StyleRec.Dimscale > 0 ? StyleRec.Dimscale : 1) : 1);

        public double Gap1 => _s.Gap1 * K;
        public double Gap2 => _s.Gap2 * K;

        /// <summary>도면 단위 치수 문자 높이</summary>
        public double TextH => _s.ScaleBy == DmScaleBy.TextHeight ? _s.TextHeight : StyleRec.Dimtxt * (StyleRec.Dimscale > 0 ? StyleRec.Dimscale : 1) * (_s.ScaleDims ? (_s.Mul > 0 ? _s.Mul : 1) : 1);

        public T Add<T>(T d) where T : Dimension
        {
            var db = Acad.Db;
            d.SetDatabaseDefaults(db);
            d.DimensionStyle = Style;
            if (!string.IsNullOrWhiteSpace(_s.Layer)) { Layer.LayerDb.Ensure(_tr, db, _s.Layer.Trim(), 7); d.Layer = _s.Layer.Trim(); }
            var space = (BlockTableRecord)_tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            space.AppendEntity(d);
            global::DaonCad.Core.AnnotationFont.Register(_tr, d, true);
            if (_s.ScaleBy == DmScaleBy.TextHeight && StyleRec.Dimtxt > 0) d.Dimscale = _s.TextHeight / StyleRec.Dimtxt;
            else if (_s.ScaleDims) d.Dimscale = (_s.Mul > 0 ? _s.Mul : 1) * (StyleRec.Dimscale > 0 ? StyleRec.Dimscale : 1);
            if (!_s.StyleExo) d.Dimexo = _s.Gap3 * K / (d.Dimscale > 0 ? d.Dimscale : 1);
            Made.Add(d.ObjectId);
            return d;
        }

        public RotatedDimension Rot(double rot, Point3d p1, Point3d p2, Point3d line, string text = "") =>
            Add(new RotatedDimension(rot, p1, p2, line, text ?? "", Style));

        public AlignedDimension Ali(Point3d p1, Point3d p2, Point3d line, string text = "") =>
            Add(new AlignedDimension(p1, p2, line, text ?? "", Style));
    }

    /// <summary>치수 작성 명령 공용 입력</summary>
    internal static class DmInput
    {
        /// <summary>점들 모으기: 블록 삽입점·점·원 중심·선 끝점·폴리선 정점</summary>
        public static List<Point3d> Points(Transaction tr, IEnumerable<ObjectId> ids, bool blocks = true, bool points = true, bool circles = true, bool lines = true)
        {
            var res = new List<Point3d>();
            foreach (var id in ids)
                switch (tr.GetObject(id, OpenMode.ForRead))
                {
                    case BlockReference br when blocks: res.Add(br.Position); break;
                    case DBPoint p when points: res.Add(p.Position); break;
                    case Circle c when circles: res.Add(c.Center); break;
                    case Line l when lines: res.Add(l.StartPoint); res.Add(l.EndPoint); break;
                    case Polyline pl when lines: for (int i = 0; i < pl.NumberOfVertices; i++) res.Add(pl.GetPoint3dAt(i)); break;
                    case Arc a when lines: res.Add(a.StartPoint); res.Add(a.EndPoint); break;
                }
            return res;
        }

        /// <summary>간격 묻기 [자동(A)/고정값비율(F)] (DMSPACE와 같은 설정)</summary>
        public static double? Gap(Dimension basis, string prompt)
        {
            var s = SettingsStore.Load<DmSpaceSettings>("DMSPACE");
            double auto = s.UseDimdli ? basis.Dimdli * (basis.Dimscale > 0 ? basis.Dimscale : 1) : DmCore.TextHeight(basis) * s.AutoMul;
            if (s.AutoNoPrompt) return auto;
            var o = new PromptDoubleOptions($"\n{prompt} 입력 또는 [자동(A)/고정값비율(F)] <{s.Last}>: ") { AllowNone = true, AllowNegative = false, AppendKeywordsToMessage = false };
            o.Keywords.Add("A"); o.Keywords.Add("F");
            var g = Acad.Ed.GetDouble(o);
            double gap;
            if (g.Status == PromptStatus.Keyword && g.StringResult == "A") gap = auto;
            else if (g.Status == PromptStatus.Keyword)
            {
                var ratio = Acad.GetDouble($"고정 간격 {s.Fixed} × 비율", 1, false);
                if (ratio == null) return null;
                gap = s.Fixed * ratio.Value;
            }
            else if (g.Status == PromptStatus.OK) gap = g.Value;
            else if (g.Status == PromptStatus.None) gap = s.Last;
            else return null;
            s.Last = gap;
            SettingsStore.Save("DMSPACE", s);
            return gap;
        }
    }
}
