using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Civil.Terrain;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.SiteCommands))]

namespace DaonCad.Civil.Survey
{
    public enum ZtMode
    {
        [Label("1. 문자 내용으로 Z 값 점 생성")] TextToPoint,
        [Label("2. 점 객체의 Z 값으로 문자 생성")] PointToText,
        [Label("3. 블록의 Z 값으로 문자 생성")] BlockToText,
        [Label("4. 선, 3D 폴리선 정점 Z 값 점·문자")] LineVertices,
        [Label("5. 선 위 지정한 점의 Z 값 문자")] PickOnLine,
        [Label("6. 문자 주변 점 Z 값 올리기")] RaisePoints,
        [Label("7. 문자 주변 블록 Z 값 올리기")] RaiseBlocks,
        [Label("8. Z 값 점 생성, 문자 쓰기")] PickAndWrite,
    }

    public enum TextBase
    {
        [Label("문자 삽입점 (왼쪽 아래)")] Insertion,
        [Label("문자 정렬점")] Alignment,
    }

    public sealed class ZTextSettings
    {
        [Setting("기능", "기능", Radio = true)]
        public ZtMode Mode { get; set; } = ZtMode.TextToPoint;

        [Setting("점 삽입 기준", "문자 → 점 (1)", EnableIf = "Mode=TextToPoint", Radio = true)]
        public TextBase PointBase { get; set; } = TextBase.Insertion;

        [Setting("기준과 점 이격 X", "문자 → 점 (1)", EnableIf = "Mode=TextToPoint")]
        public double PointOffsetX { get; set; }

        [Setting("기준과 점 이격 Y", "문자 → 점 (1)", EnableIf = "Mode=TextToPoint")]
        public double PointOffsetY { get; set; }

        [Setting("문자 자체 Z 값도 설정", "문자 → 점 (1)", EnableIf = "Mode=TextToPoint")]
        public bool SetTextZ { get; set; }

        [Setting("문자 삽입점부터 검색 범위 X (±)", "주변 Z 올리기 (6, 7)", EnableIf = "Mode=RaisePoints|RaiseBlocks", Tip = "문자 왼쪽 아래부터. 음수면 왼쪽")]
        public double SearchX { get; set; } = -1;

        [Setting("검색 범위 Y (±)", "주변 Z 올리기 (6, 7)", EnableIf = "Mode=RaisePoints|RaiseBlocks", Tip = "음수면 아래쪽")]
        public double SearchY { get; set; } = -1;

        [Setting("바꾼 객체 레이어 변경", "주변 Z 올리기 (6, 7)", EnableIf = "Mode=RaisePoints|RaiseBlocks")]
        public bool ChangeLayer { get; set; }

        [Setting("바꿀 레이어", "주변 Z 올리기 (6, 7)", EnableIf = "Mode=RaisePoints|RaiseBlocks,ChangeLayer", Pick = PickKind.Layer)]
        public string ChangedLayer { get; set; } = "DC-측량-Z변경";

        [Setting("특정 블록만 (쉼표로)", "주변 Z 올리기 (6, 7)", EnableIf = "Mode=RaiseBlocks")]
        public string BlockNames { get; set; } = "";

        [Setting("Z 값은 다른 문자에서", "Z 값 입력 (8)", EnableIf = "Mode=PickAndWrite", Tip = "해제하면 명령창에 직접 입력")]
        public bool ValueFromText { get; set; }

        [Setting("글꼴 (문자 스타일)", "문자", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("높이", "문자", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.5;

        [Setting("폭", "문자", Column = 1)]
        public double WidthFactor { get; set; } = 1;

        [Setting("정렬", "문자", Column = 1)]
        public TextAlign Align { get; set; } = TextAlign.Left;

        [Setting("점과 문자 이격 X", "문자", Column = 1)]
        public double TextOffsetX { get; set; } = 0.2;

        [Setting("점과 문자 이격 Y", "문자", Column = 1)]
        public double TextOffsetY { get; set; } = 0.2;

        [Setting("소수 자리", "문자", Column = 1)]
        public int Decimals { get; set; } = 2;

        [Setting("Z 값 0 제외", "문자", Column = 1)]
        public bool ExcludeZero { get; set; } = true;

        [Setting("문자에 Z 값 입력", "문자", Column = 1)]
        public bool TextAtZ { get; set; }

        [Setting("점(POINT)도 생성", "문자", Column = 1, EnableIf = "Mode=LineVertices|PickOnLine|PickAndWrite")]
        public bool MakePoint { get; set; } = true;

        [Setting("문자 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-측량-Z문자";

        [Setting("점 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string PointLayer { get; set; } = "DC-측량-Z점";
    }

    public enum ZlMode
    {
        [Label("점 지정, EL 문자 선택(입력)")] PointText,
        [Label("Z 값이 있는 객체 하나씩 선택")] ObjectEach,
        [Label("Z 값이 있는 객체 여러 개 선택")] ObjectMulti,
    }

    public enum ZlSort
    {
        [Label("X 좌 → 우")] XAsc,
        [Label("X 우 → 좌")] XDesc,
        [Label("Y 위 → 아래")] YDesc,
        [Label("Y 아래 → 위")] YAsc,
    }

    public sealed class ZLineSettings
    {
        [Setting("실행 방식", "설정", Radio = true)]
        public ZlMode Mode { get; set; } = ZlMode.PointText;

        [Setting("여러 개 정렬", "설정", EnableIf = "Mode=ObjectMulti")]
        public ZlSort Sort { get; set; } = ZlSort.XAsc;

        [Setting("EL 또는 Z 값 0 이하는 무시", "설정")]
        public bool IgnoreNonPositive { get; set; } = true;

        [Setting("문자", "객체 종류")]
        public bool UseText { get; set; } = true;

        [Setting("점", "객체 종류")]
        public bool UsePoint { get; set; } = true;

        [Setting("블록", "객체 종류")]
        public bool UseBlock { get; set; } = true;

        [Setting("문자 연결 위치", "객체 종류", Radio = true)]
        public TextBase TextBase { get; set; } = TextBase.Insertion;

        [Setting("3D 폴리선으로 그리기", "그리기", Column = 1, Tip = "해제하면 선(LINE)")]
        public bool Poly3d { get; set; } = true;

        [Setting("레이어", "그리기", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-측량-Z선";

        [Setting("색상 (ACI, 256=ByLayer)", "그리기", Column = 1)]
        public int Color { get; set; } = 256;
    }

    public enum MissingZ
    {
        [Label("사용자가 EL 선택 또는 입력")] Ask,
        [Label("앞뒤 정점으로 보간")] Interpolate,
        [Label("그 객체는 건너뛰기")] Skip,
        [Label("이전 정점의 Z 값")] Previous,
    }

    public sealed class To3dSettings
    {
        [Setting("선 (LINE)", "변환 대상")]
        public bool UseLine { get; set; } = true;

        [Setting("폴리선", "변환 대상")]
        public bool UsePolyline { get; set; } = true;

        [Setting("특정 레이어 선택 제외", "변환 대상")]
        public bool ExcludeLayers { get; set; } = true;

        [Setting("제외 레이어 (쉼표로)", "변환 대상", EnableIf = "ExcludeLayers", Pick = PickKind.Layer)]
        public string ExcludedLayers { get; set; } = "*문자*,*TEXT*,*치수*,*DIM*,*해치*,*HATCH*";

        [Setting("삼각망(3D면) 높이 먼저", "Z 값 찾기", Tip = "도면에 삼각망이 있으면 그 높이를 쓴다")]
        public bool UseTin { get; set; }

        [Setting("점(POINT) 검색", "Z 값 찾기")]
        public bool UsePoints { get; set; } = true;

        [Setting("점 검색 반경", "Z 값 찾기", EnableIf = "UsePoints")]
        public double Radius { get; set; } = 0.05;

        [Setting("문자 검색", "Z 값 찾기")]
        public bool UseText { get; set; } = true;

        [Setting("문자 검색 X", "Z 값 찾기", EnableIf = "UseText", Tip = "정점에서 문자 삽입점까지 범위 (부호 주의)")]
        public double TextX1 { get; set; } = 0.5;

        [Setting("문자 검색 Y", "Z 값 찾기", EnableIf = "UseText")]
        public double TextY1 { get; set; } = 0.5;

        [Setting("두 번째 문자 검색 사용", "Z 값 찾기", EnableIf = "UseText")]
        public bool UseText2 { get; set; } = true;

        [Setting("두 번째 X", "Z 값 찾기", EnableIf = "UseText,UseText2")]
        public double TextX2 { get; set; } = -0.5;

        [Setting("두 번째 Y", "Z 값 찾기", EnableIf = "UseText,UseText2")]
        public double TextY2 { get; set; } = -0.5;

        [Setting("특정 레이어 점·문자만 검색 (쉼표)", "Z 값 찾기", Pick = PickKind.Layer, Tip = "EL 문자 레이어만 지정하면 다른 숫자 문자를 잘못 읽지 않음. 비우면 전체")]
        public string SearchLayers { get; set; } = "";

        [Setting("여러 개 검색되면 직접 선택", "Z 값 찾기", Tip = "해제하면 가장 가까운 것")]
        public bool AskIfMany { get; set; }

        [Setting("Z 값을 못 찾은 정점", "Z 값 찾기", Radio = true)]
        public MissingZ Missing { get; set; } = MissingZ.Interpolate;

        [Setting("못 찾은 정점에 원 표시 ('_CT3D_찾지못함')", "결과", Column = 1)]
        public bool MarkMissing { get; set; } = true;

        [Setting("원 반지름", "결과", Column = 1, EnableIf = "MarkMissing")]
        public double MarkRadius { get; set; } = 1;

        [Setting("모든 정점 못 찾은 선은 레이어 옮기기", "결과", Column = 1)]
        public bool MoveFailed { get; set; } = true;

        [Setting("옮길 레이어", "결과", Column = 1, EnableIf = "MoveFailed", Pick = PickKind.Layer)]
        public string FailLayer { get; set; } = "_CT3D_변환못함";

        [Setting("변환된 선 레이어 바꾸기", "결과", Column = 1)]
        public bool ChangeLayer { get; set; }

        [Setting("바꿀 레이어", "결과", Column = 1, EnableIf = "ChangeLayer", Pick = PickKind.Layer)]
        public string ResultLayer { get; set; } = "DC-현황-3D";

        [Setting("변환된 선 색 (ACI, 256 = 그대로)", "결과", Column = 1)]
        public int ResultColor { get; set; } = 256;

        [Setting("원래 객체 지우기", "결과", Column = 1)]
        public bool DeleteOriginal { get; set; } = true;
    }

    public sealed class Offset3dSettings
    {
        [Setting("Offset 정점에 점(POINT) 만들기", "설정")]
        public bool MakePoints { get; set; }

        [Setting("점 레이어", "설정", EnableIf = "MakePoints", Pick = PickKind.Layer)]
        public string PointLayer { get; set; } = "DC-현황-점";

        [Setting("Offset 선 레이어 (비우면 원본과 같게)", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "";

        // 실행 중 기억 (설정창에 안 보임)
        public double Distance { get; set; } = 1;
        public double DeltaZ { get; set; }
        public bool ZFromText { get; set; }
    }

    public enum WallKind
    {
        [Label("펜스")] Fence,
        [Label("담장")] Wall,
        [Label("옹벽")] Retaining,
    }

    public sealed class SiteUtilSettings
    {
        [Setting("법면 표시 간격", "법면 표시", Tip = "상단선을 따라 이 간격마다 긴 선·짧은 선")]
        public double SlopeInterval { get; set; } = 2;

        [Setting("짧은 선 비율", "법면 표시", Options = "0.3,0.5,0.6")]
        public double ShortRatio { get; set; } = 0.5;

        [Setting("법면 레이어", "법면 표시", Pick = PickKind.Layer)]
        public string SlopeLayer { get; set; } = "DC-현황-법면";

        [Setting("담장·구조물 표기 간격", "담장·구조물")]
        public double SymbolInterval { get; set; } = 2;

        [Setting("심볼 크기", "담장·구조물")]
        public double SymbolSize { get; set; } = 0.5;

        [Setting("선택한 선의 레이어에 맞춤", "담장·구조물")]
        public bool SymbolLayerFromObject { get; set; }

        [Setting("담장·구조물 레이어", "담장·구조물", Pick = PickKind.Layer, EnableIf = "!SymbolLayerFromObject")]
        public string SymbolLayer { get; set; } = "DC-현황-구조물";

        [Setting("석축 표기 각도 (°)", "담장·구조물", Tip = "작을수록 촘촘")]
        public double StoneAngle { get; set; } = 45;

        [Setting("세 점 지정은 항상 1·2점에 직각", "건물", Tip = "해제하면 세 번째 점에 맞춘 평행사변형")]
        public bool BuildingRight { get; set; } = true;

        [Setting("건물 레이어", "건물", Pick = PickKind.Layer)]
        public string BuildingLayer { get; set; } = "DC-현황-건물";

        [Setting("건물 명칭 (쉼표로)", "명칭 쓰기", Column = 1)]
        public string BuildingNames { get; set; } = "주택,창고,축사,상가,공장,교회,학교,비닐하우스,컨테이너";

        [Setting("시설 명칭 (쉼표로)", "명칭 쓰기", Column = 1)]
        public string FacilityNames { get; set; } = "전주,가로등,맨홀,소화전,표지판,신호등,수목,경계석,배수관,옹벽";

        [Setting("명칭 문자 높이", "명칭 쓰기", Column = 1, Pick = PickKind.TextHeight)]
        public double NameHeight { get; set; } = 1.5;

        [Setting("명칭 레이어", "명칭 쓰기", Column = 1, Pick = PickKind.Layer)]
        public string NameLayer { get; set; } = "DC-현황-명칭";

        [Setting("물 방향 크기", "물 방향", Column = 1)]
        public double WaterSize { get; set; } = 3;

        [Setting("두 점 중간에서 띄울 간격", "물 방향", Column = 1)]
        public double WaterOffset { get; set; }

        [Setting("배수 상세 크기", "배수 상세", Column = 1)]
        public double DrainSize { get; set; } = 1;

        [Setting("암거 상단 두께 T 입력", "배수 상세", Column = 1)]
        public bool CulvertT { get; set; }

        [Setting("배수 상세 레이어", "배수 상세", Column = 1, Pick = PickKind.Layer)]
        public string DrainLayer { get; set; } = "DC-현황-배수상세";

        [Setting("물 방향 레이어", "물 방향", Column = 1, Pick = PickKind.Layer)]
        public string WaterLayer { get; set; } = "DC-현황-물방향";
    }

    /// <summary>
    /// 현황도 정리: SVZT Z 값 점 ↔ 문자 (8가지), SVZL Z 값 선 그리기, SVZ3 선 정점 Z 값으로 3D선 변환,
    /// SVPO 현황 3D 폴리선 Offset, SVU 현황 정리 유틸 (법면·건물·명칭·물 방향).
    /// </summary>
    public sealed class SiteCommands
    {
        // ── 공통 ────────────────────────────────────────

        /// <summary>문자 정보: 삽입점(왼쪽 아래), 정렬점, 내용</summary>
        internal static bool TextInfo(DBObject o, out Point3d ins, out Point3d align, out string text)
        {
            ins = align = Point3d.Origin; text = null;
            if (o is DBText t)
            {
                ins = t.Position;
                align = t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase ? t.Position : t.AlignmentPoint;
                text = t.TextString;
                return true;
            }
            if (o is MText m)
            {
                ins = align = m.Location;
                text = m.Text;
                return true;
            }
            return false;
        }

        private static TextHorizontalMode H(TextAlign a) =>
            a == TextAlign.Left ? TextHorizontalMode.TextLeft : a == TextAlign.Center ? TextHorizontalMode.TextCenter : TextHorizontalMode.TextRight;

        private static void ZText(Transaction tr, ZTextSettings s, double x, double y, double z)
        {
            var pos = new Point3d(x + s.TextOffsetX, y + s.TextOffsetY, s.TextAtZ ? z : 0);
            var id = Acad.AddText(tr, pos, s.TextHeight, Acad.Fmt(z, s.Decimals), s.TextLayer, 0, H(s.Align), TextVerticalMode.TextBase);
            ((DBText)tr.GetObject(id, OpenMode.ForWrite)).WidthFactor = s.WidthFactor <= 0 ? 1 : s.WidthFactor;
        }

        private static void ZPoint(Transaction tr, ZTextSettings s, double x, double y, double z) =>
            Acad.Add(tr, new DBPoint(new Point3d(x, y, z)), s.PointLayer);

        private static ObjectId[] Select(string msg, string types)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types) }));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        private static List<ObjectId> AllOf(Transaction tr, params Type[] types)
        {
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var cls = types.Select(t => RXObject.GetClass(t)).ToList();
            return space.Cast<ObjectId>().Where(id => !id.IsErased && cls.Any(c => id.ObjectClass.IsDerivedFrom(c))).ToList();
        }

        // ── SVZT ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVZT", CommandFlags.Modal)]
        public void ZTexts()
        {
            const string code = "SVZT";
            var s = SettingsStore.Load<ZTextSettings>(code);
            if (SettingsDialog.Show(code, "Z 값 점 ↔ 문자 생성", "EL 문자로 Z 값 점을 만들거나, 점·블록·선 정점의 Z 값을 문자로 씁니다.", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.TextLayer, 2);
                Acad.EnsureLayer(tr, s.PointLayer, 1);
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureVisiblePoints();
                switch (s.Mode)
                {
                    case ZtMode.TextToPoint:
                        {
                            var ids = Select("Z 값 점을 만들 문자 선택: ", "TEXT,MTEXT");
                            if (ids == null) return;
                            foreach (var id in ids)
                            {
                                var o = tr.GetObject(id, OpenMode.ForRead);
                                if (!TextInfo(o, out var ins, out var al, out var t)) continue;
                                var z = SectionMath.LastNumber(t);
                                if (z == null || s.ExcludeZero && Math.Abs(z.Value) < 1e-12) continue;
                                var b = s.PointBase == TextBase.Insertion ? ins : al;
                                ZPoint(tr, s, b.X + s.PointOffsetX, b.Y + s.PointOffsetY, z.Value);
                                if (s.SetTextZ)
                                {
                                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                                    e.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, z.Value - ins.Z)));
                                }
                                n++;
                            }
                            break;
                        }
                    case ZtMode.PointToText:
                    case ZtMode.BlockToText:
                        {
                            bool blk = s.Mode == ZtMode.BlockToText;
                            var ids = Select(blk ? "Z 값 문자를 쓸 블록 선택: " : "Z 값 문자를 쓸 점 선택: ", blk ? "INSERT" : "POINT");
                            if (ids == null) return;
                            foreach (var id in ids)
                            {
                                var o = tr.GetObject(id, OpenMode.ForRead);
                                var p = o is DBPoint dp ? dp.Position : ((BlockReference)o).Position;
                                if (s.ExcludeZero && Math.Abs(p.Z) < 1e-12) continue;
                                ZText(tr, s, p.X, p.Y, p.Z);
                                n++;
                            }
                            break;
                        }
                    case ZtMode.LineVertices:
                        {
                            var ids = Select("Z 값을 표기할 선, 3D 폴리선 선택: ", "LINE,POLYLINE,LWPOLYLINE");
                            if (ids == null) return;
                            var seen = new HashSet<(long, long)>();
                            foreach (var id in ids)
                                foreach (var p in TerrainSource.Vertices((Entity)tr.GetObject(id, OpenMode.ForRead), tr, out _, out _))
                                {
                                    if (s.ExcludeZero && Math.Abs(p.Z) < 1e-12) continue;
                                    if (!seen.Add(((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000)))) continue;
                                    if (s.MakePoint) ZPoint(tr, s, p.X, p.Y, p.Z);
                                    ZText(tr, s, p.X, p.Y, p.Z);
                                    n++;
                                }
                            break;
                        }
                    case ZtMode.PickOnLine:
                        while (true)
                        {
                            var o = new PromptEntityOptions("\nZ 값이 있는 선 위의 점 지정 (끝내려면 엔터): ") { AllowNone = true };
                            o.SetRejectMessage("\n선을 선택하세요.");
                            o.AddAllowedClass(typeof(Curve), false);
                            var r = Acad.Ed.GetEntity(o);
                            if (r.Status != PromptStatus.OK) break;
                            var c = (Curve)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                            var pick = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                            var p = c.GetClosestPointTo(new Point3d(pick.X, pick.Y, 0), Vector3d.ZAxis, false);
                            if (s.ExcludeZero && Math.Abs(p.Z) < 1e-12) { Acad.Write("\nZ 값이 0입니다."); continue; }
                            if (s.MakePoint) ZPoint(tr, s, p.X, p.Y, p.Z);
                            ZText(tr, s, p.X, p.Y, p.Z);
                            Acad.Write($"\nZ = {Acad.Fmt(p.Z, s.Decimals)}");
                            Acad.Db.TransactionManager.QueueForGraphicsFlush();
                            n++;
                        }
                        break;
                    case ZtMode.RaisePoints:
                    case ZtMode.RaiseBlocks:
                        n = Raise(tr, s);
                        if (n < 0) return;
                        break;
                    case ZtMode.PickAndWrite:
                        while (true)
                        {
                            var p = Acad.GetPoint("Z 값 점을 만들 위치 지정 (끝내려면 엔터): ");
                            if (p == null) break;
                            var z = s.ValueFromText ? Acad.GetNumberFromTextOrInput("Z 값 문자 선택") : Acad.GetDouble("Z 값 입력: ");
                            if (z == null) break;
                            if (s.MakePoint) ZPoint(tr, s, p.Value.X, p.Value.Y, z.Value);
                            ZText(tr, s, p.Value.X, p.Value.Y, z.Value);
                            Acad.Db.TransactionManager.QueueForGraphicsFlush();
                            n++;
                        }
                        break;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{LabelAttribute.Of(s.Mode)}: {n}개");
        }

        /// <summary>문자 주변(삽입점부터 X·Y 범위) 점·블록 Z를 문자 숫자로</summary>
        private static int Raise(Transaction tr, ZTextSettings s)
        {
            var ids = Select("EL 문자 선택: ", "TEXT,MTEXT");
            if (ids == null) return -1;
            bool blk = s.Mode == ZtMode.RaiseBlocks;
            var names = new HashSet<string>(s.BlockNames.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var cands = AllOf(tr, blk ? typeof(BlockReference) : typeof(DBPoint)).Select(id =>
            {
                var o = tr.GetObject(id, OpenMode.ForRead);
                return (id, p: o is DBPoint dp ? dp.Position : ((BlockReference)o).Position, name: o is BlockReference br ? BlockName(tr, br) : "");
            }).Where(c => !blk || names.Count == 0 || names.Contains(c.name)).ToList();
            if (s.ChangeLayer) Acad.EnsureLayer(tr, s.ChangedLayer, 6);
            // 점마다 가장 가까운 문자 값 (한 점이 여러 문자 검색 범위에 걸리면 나중 문자가 덮어쓰지 않게)
            var best = new Dictionary<ObjectId, (double d, double z)>();
            const double eps = 1e-4; // 문자가 점 위치에 정확히 놓인 도면: 경계 부동소수 오차로 빠지지 않게 (0.1mm)
            foreach (var id in ids)
            {
                if (!TextInfo(tr.GetObject(id, OpenMode.ForRead), out var ins, out _, out var t)) continue;
                var z = SectionMath.LastNumber(t);
                if (z == null) continue;
                double x1 = Math.Min(ins.X, ins.X + s.SearchX) - eps, x2 = Math.Max(ins.X, ins.X + s.SearchX) + eps;
                double y1 = Math.Min(ins.Y, ins.Y + s.SearchY) - eps, y2 = Math.Max(ins.Y, ins.Y + s.SearchY) + eps;
                foreach (var c in cands.Where(c => c.p.X >= x1 && c.p.X <= x2 && c.p.Y >= y1 && c.p.Y <= y2))
                {
                    double d = (c.p.X - ins.X) * (c.p.X - ins.X) + (c.p.Y - ins.Y) * (c.p.Y - ins.Y);
                    if (!best.TryGetValue(c.id, out var cur) || d < cur.d) best[c.id] = (d, z.Value);
                }
            }
            foreach (var kv in best)
            {
                var e = (Entity)tr.GetObject(kv.Key, OpenMode.ForWrite);
                double z = kv.Value.z;
                if (e is DBPoint dp) dp.Position = new Point3d(dp.Position.X, dp.Position.Y, z);
                else if (e is BlockReference br) br.Position = new Point3d(br.Position.X, br.Position.Y, z);
                if (s.ChangeLayer) e.Layer = s.ChangedLayer;
            }
            return best.Count;
        }

        internal static string BlockName(Transaction tr, BlockReference br) =>
            ((BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead)).Name;

        // ── SVZL ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVZL", CommandFlags.Modal)]
        public void ZLine()
        {
            const string code = "SVZL";
            var s = SettingsStore.Load<ZLineSettings>(code);
            if (SettingsDialog.Show(code, "Z값 선 그리기", "점을 지정해 EL 문자를 고르거나, Z 값이 있는 문자·점·블록을 골라 3D 선을 그립니다.", s,
                    new[] { new DialogAction("go", "그리기") }) == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) { Acad.EnsureLayer(tr, s.Layer, 4); global::DaonCad.Core.AnnotationFont.Commit(tr); }
            int drawn = s.Mode == ZlMode.ObjectMulti ? ZLineMulti(s) : ZLineEach(s);
            Acad.Write($"\nZ 값 선 {drawn}개 그림");
        }

        private string Types(ZLineSettings s) =>
            string.Join(",", new[] { s.UseText ? "TEXT,MTEXT" : null, s.UsePoint ? "POINT" : null, s.UseBlock ? "INSERT" : null }.Where(t => t != null));

        /// <summary>문자·점·블록 → 연결 위치와 Z</summary>
        private static Point3d? ZOf(DBObject o, ZLineSettings s)
        {
            if (TextInfo(o, out var ins, out var al, out var t))
            {
                var z = SectionMath.LastNumber(t);
                if (z == null) return null;
                var b = s.TextBase == TextBase.Insertion ? ins : al;
                return new Point3d(b.X, b.Y, z.Value);
            }
            if (o is DBPoint p) return p.Position;
            if (o is BlockReference br) return br.Position;
            return null;
        }

        private int ZLineEach(ZLineSettings s)
        {
            bool objMode = s.Mode == ZlMode.ObjectEach;
            bool inputMode = false;
            var pts = new List<Point3d>();
            var drawn = new List<ObjectId>();
            int lines = 0;
            var types = Types(s);
            void Redraw()
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in drawn) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                    drawn.Clear();
                    if (pts.Count >= 2) drawn.AddRange(DrawZ(tr, pts, s));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Db.TransactionManager.QueueForGraphicsFlush();
            }
            void Finish() { if (pts.Count >= 2) lines++; pts.Clear(); drawn.Clear(); }

            while (true)
            {
                string kw = pts.Count > 0 ? " [객체 선택(S)/명령 취소(U)/새 시작점(N)]" : " [객체 선택(S)]";
                if (objMode) kw = kw.Replace("객체 선택(S)", "점 지정(S)");
                Point3d? next = null;
                if (!objMode)
                {
                    var o = new PromptPointOptions("\n" + (pts.Count == 0 ? "시작 점 지정" : "다음 점 지정") + " 또는" + kw + ": ") { AllowNone = true, AppendKeywordsToMessage = false };
                    o.Keywords.Add("S"); if (pts.Count > 0) { o.Keywords.Add("U"); o.Keywords.Add("N"); }
                    if (pts.Count > 0) { o.UseBasePoint = true; o.BasePoint = new Point3d(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, 0); }
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        if (r.StringResult == "S") { objMode = true; continue; }
                        if (r.StringResult == "U") { pts.RemoveAt(pts.Count - 1); Redraw(); continue; }
                        if (r.StringResult == "N") { Finish(); continue; }
                    }
                    if (r.Status != PromptStatus.OK) break;
                    var p = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    var z = PickEl(ref inputMode, pts.Count > 0 ? pts[pts.Count - 1].Z : 0);
                    if (z == null) break;
                    next = new Point3d(p.X, p.Y, z.Value);
                }
                else
                {
                    var o = new PromptEntityOptions("\nZ 값이 있는 문자, 점, 블록 객체 선택 또는" + kw + ": ") { AllowNone = true, AppendKeywordsToMessage = false };
                    o.Keywords.Add("S"); if (pts.Count > 0) { o.Keywords.Add("U"); o.Keywords.Add("N"); }
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        if (r.StringResult == "S") { objMode = false; continue; }
                        if (r.StringResult == "U") { pts.RemoveAt(pts.Count - 1); Redraw(); continue; }
                        if (r.StringResult == "N") { Finish(); continue; }
                    }
                    if (r.Status != PromptStatus.OK) break;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var obj = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                        if (!types.Contains(obj is DBText ? "TEXT" : obj is MText ? "MTEXT" : obj is DBPoint ? "POINT" : obj is BlockReference ? "INSERT" : "?"))
                        { Acad.Write("\n설정에서 체크한 객체 종류가 아닙니다."); continue; }
                        next = ZOf(obj, s);
                    }
                    if (next == null) { Acad.Write("\n선택한 객체에서 Z 값을 찾지 못했습니다."); continue; }
                }
                if (s.IgnoreNonPositive && next.Value.Z <= 0) { Acad.Write("\nZ 값이 0 이하라 건너뜁니다."); continue; }
                pts.Add(next.Value);
                Acad.Write($"\n점 {pts.Count}: Z = {Acad.Fmt(next.Value.Z, 3)}");
                Redraw();
            }
            Finish();
            return lines;
        }

        /// <summary>
        /// 지정 점의 EL: 문자(블록·외부참조 안 문자 포함) 선택 또는 [값 입력(E)].
        /// E로 바꾸면 [문자 선택(T)] 전까지 계속 값 입력 상태.
        /// </summary>
        internal static double? PickEl(ref bool inputMode, double last)
        {
            while (true)
            {
                if (inputMode)
                {
                    var o = new PromptDoubleOptions($"\n지정 점의 EL 값 입력 또는 [문자 선택(T)] <{Acad.Fmt(last, 3)}>: ")
                    { AllowNone = true, AllowNegative = true, DefaultValue = last, UseDefaultValue = true, AppendKeywordsToMessage = false };
                    o.Keywords.Add("T");
                    var r = Acad.Ed.GetDouble(o);
                    if (r.Status == PromptStatus.Keyword) { inputMode = false; continue; }
                    if (r.Status == PromptStatus.None) return last;
                    return r.Status == PromptStatus.OK ? r.Value : (double?)null;
                }
                var no = new PromptNestedEntityOptions("\n지정 점의 EL 값 문자 선택 또는 [EL 값 입력(E)]: ") { AllowNone = false, AppendKeywordsToMessage = false };
                no.Keywords.Add("E");
                var nr = Acad.Ed.GetNestedEntity(no);
                if (nr.Status == PromptStatus.Keyword) { inputMode = true; continue; }
                if (nr.Status != PromptStatus.OK) return null;
                string str = null;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var o = tr.GetObject(nr.ObjectId, OpenMode.ForRead);
                    if (o is DBText dt) str = dt.TextString;
                    else if (o is MText mt) str = mt.Text;
                    else if (o is AttributeReference ar) str = ar.TextString;
                }
                var v = SectionMath.LastNumber(str ?? "");
                if (v != null) return v;
                Acad.Write("\n선택한 객체에서 숫자를 찾지 못했습니다.");
            }
        }

        private int ZLineMulti(ZLineSettings s)
        {
            int n = 0;
            while (true)
            {
                var ids = Select("Z 값 선을 그릴 객체들 선택: ", Types(s));
                if (ids == null) break;
                var pts = new List<Point3d>();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in ids)
                    {
                        var p = ZOf(tr.GetObject(id, OpenMode.ForRead), s);
                        if (p != null && !(s.IgnoreNonPositive && p.Value.Z <= 0)) pts.Add(p.Value);
                    }
                    switch (s.Sort)
                    {
                        case ZlSort.XDesc: pts = pts.OrderByDescending(p => p.X).ToList(); break;
                        case ZlSort.YDesc: pts = pts.OrderByDescending(p => p.Y).ToList(); break;
                        case ZlSort.YAsc: pts = pts.OrderBy(p => p.Y).ToList(); break;
                        default: pts = pts.OrderBy(p => p.X).ToList(); break;
                    }
                    if (pts.Count >= 2) { DrawZ(tr, pts, s); n++; }
                    else Acad.Write("\nZ 값이 있는 객체가 2개 이상 필요합니다.");
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            return n;
        }

        private static List<ObjectId> DrawZ(Transaction tr, List<Point3d> pts, ZLineSettings s)
        {
            var ids = new List<ObjectId>();
            if (s.Poly3d)
            {
                var pl = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(pts.ToArray()), false);
                TinCommands.Colorize(pl, s.Color);
                ids.Add(Acad.Add(tr, pl, s.Layer));
            }
            else
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    var ln = new Line(pts[i], pts[i + 1]);
                    TinCommands.Colorize(ln, s.Color);
                    ids.Add(Acad.Add(tr, ln, s.Layer));
                }
            return ids;
        }

        // ── SVZ3 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVZ3", CommandFlags.Modal)]
        public void To3d()
        {
            const string code = "SVZ3";
            var s = SettingsStore.Load<To3dSettings>(code);
            if (SettingsDialog.Show(code, "선 정점 Z 값으로 3D선 변환",
                    "2D 선·폴리선의 정점마다 근처 점(POINT) Z 값이나 EL 문자를 찾아 3D 선으로 바꿉니다.", s,
                    new[] { new DialogAction("go", "선택해 변환") }) == null) return;
            var types = new List<string>();
            if (s.UseLine) types.Add("LINE");
            if (s.UsePolyline) types.Add("LWPOLYLINE,POLYLINE");
            if (types.Count == 0) { Acad.Write("\n변환 대상(선, 폴리선)을 하나 이상 체크하세요."); return; }
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, string.Join(",", types)) };
            if (s.ExcludeLayers && !string.IsNullOrWhiteSpace(s.ExcludedLayers))
            {
                tv.Add(new TypedValue((int)DxfCode.Operator, "<NOT"));
                tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", s.ExcludedLayers.Split(',').Select(l => l.Trim()))));
                tv.Add(new TypedValue((int)DxfCode.Operator, "NOT>"));
            }
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n3D로 바꿀 선 선택: " }, new SelectionFilter(tv.ToArray()));
            if (sel.Status != PromptStatus.OK) return;

            int done = 0, skipped = 0, asked = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tin tin = null;
                if (s.UseTin)
                {
                    var faces = TerrainSource.AllFaces(tr);
                    if (faces.Count > 0) tin = TerrainSource.FromFaces(tr, faces);
                }
                var layers = string.IsNullOrWhiteSpace(s.SearchLayers) ? null
                    : new HashSet<string>(s.SearchLayers.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
                bool LayerOk(DBObject o) => layers == null || (o is Entity en && layers.Contains(en.Layer));
                var points = new List<Point3d>();
                if (s.UsePoints)
                    foreach (var id in AllOf(tr, typeof(DBPoint)))
                    {
                        var dp = (DBPoint)tr.GetObject(id, OpenMode.ForRead);
                        if (LayerOk(dp)) points.Add(dp.Position);
                    }
                var texts = new List<(Point3d p, double z)>();
                if (s.UseText)
                    foreach (var id in AllOf(tr, typeof(DBText), typeof(MText)))
                    {
                        var to = tr.GetObject(id, OpenMode.ForRead);
                        if (LayerOk(to) && TextInfo(to, out var ins, out _, out var t) && SectionMath.LastNumber(t) is double z) texts.Add((ins, z));
                    }
                bool quit = false;

                double? Choose(Point3d v, int count, string what)
                {
                    Acad.Ed.DrawVector(v + new Vector3d(-1, -1, 0), v + new Vector3d(1, 1, 0), 2, true);
                    Acad.Ed.DrawVector(v + new Vector3d(-1, 1, 0), v + new Vector3d(1, -1, 0), 2, true);
                    var kw = Acad.AskKeyword($"\n{what} {count}개 검색됨 ({v.X:F2}, {v.Y:F2}). [EL 선택·입력(E)/현재 점 건너뛰기(K)/종료(X)] <E>: ", new[] { "E", "K", "X" }, "E");
                    if (kw == null || kw == "X") { quit = true; return null; }
                    if (kw == "K") return null;
                    return Acad.GetNumberFromTextOrInput("EL 문자 선택");
                }

                double? Find(Point3d v)
                {
                    if (tin != null && tin.ZAt(v.X, v.Y) is double tz) return tz;
                    if (s.UsePoints)
                    {
                        var near = points.Where(p => Math.Sqrt(Math.Pow(p.X - v.X, 2) + Math.Pow(p.Y - v.Y, 2)) <= s.Radius)
                            .OrderBy(p => (p.X - v.X) * (p.X - v.X) + (p.Y - v.Y) * (p.Y - v.Y)).ToList();
                        if (near.Count > 1 && s.AskIfMany && near.Select(p => Math.Round(p.Z, 4)).Distinct().Count() > 1) return Choose(v, near.Count, "점");
                        if (near.Count > 0) return near[0].Z;
                    }
                    if (s.UseText)
                        foreach (var (dx, dy) in s.UseText2 ? new[] { (s.TextX1, s.TextY1), (s.TextX2, s.TextY2) } : new[] { (s.TextX1, s.TextY1) })
                        {
                            double x1 = Math.Min(v.X, v.X + dx), x2 = Math.Max(v.X, v.X + dx), y1 = Math.Min(v.Y, v.Y + dy), y2 = Math.Max(v.Y, v.Y + dy);
                            var hit = texts.Where(t => t.p.X >= x1 && t.p.X <= x2 && t.p.Y >= y1 && t.p.Y <= y2)
                                .OrderBy(t => Math.Pow(t.p.X - v.X, 2) + Math.Pow(t.p.Y - v.Y, 2)).ToList();
                            if (hit.Count > 1 && s.AskIfMany && hit.Select(h => Math.Round(h.z, 4)).Distinct().Count() > 1) return Choose(v, hit.Count, "문자");
                            if (hit.Count > 0) return hit[0].z;
                        }
                    return null;
                }
                int marked = 0, moved = 0;
                if (s.MarkMissing) Acad.EnsureLayer(tr, "_CT3D_찾지못함", 1);
                if (s.ChangeLayer) Acad.EnsureLayer(tr, s.ResultLayer, 7);

                foreach (var id in sel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var verts = TerrainSource.Vertices(ent, tr, out _, out bool closed);
                    if (ent is Polyline pl0) verts = Enumerable.Range(0, pl0.NumberOfVertices).Select(i => pl0.GetPoint3dAt(i)).ToList(); // 호 나눔 없이 정점만
                    var zs = new List<double?>();
                    foreach (var v in verts) { zs.Add(quit ? null : Find(v)); }
                    if (quit) break;
                    if (zs.Any(z => z == null) && s.MarkMissing)
                        for (int i = 0; i < zs.Count; i++)
                            if (zs[i] == null) { Acad.Add(tr, new Circle(new Point3d(verts[i].X, verts[i].Y, 0), Vector3d.ZAxis, Math.Max(0.01, s.MarkRadius)), "_CT3D_찾지못함"); marked++; }
                    if (zs.All(z => z == null) && s.Missing != MissingZ.Ask)
                    {
                        if (s.MoveFailed) { Acad.EnsureLayer(tr, s.FailLayer, 1); ent.UpgradeOpen(); ent.Layer = s.FailLayer; moved++; }
                        skipped++; continue;
                    }
                    if (zs.Any(z => z == null))
                    {
                        if (s.Missing == MissingZ.Skip) { skipped++; continue; }
                        if (s.Missing == MissingZ.Previous)
                        {
                            double? prev = zs.FirstOrDefault(z => z != null);
                            for (int i = 0; i < zs.Count; i++) { if (zs[i] == null) zs[i] = prev; else prev = zs[i]; }
                        }
                        if (s.Missing == MissingZ.Interpolate)
                        {
                            if (zs.All(z => z == null)) { skipped++; continue; }
                            zs = FillMissing(verts, zs);
                        }
                        else
                        {
                            bool stop = false;
                            for (int i = 0; i < zs.Count && !stop; i++)
                            {
                                if (zs[i] != null) continue;
                                Acad.Ed.DrawVector(verts[i] + new Vector3d(-1, -1, 0), verts[i] + new Vector3d(1, 1, 0), 1, true);
                                Acad.Ed.DrawVector(verts[i] + new Vector3d(-1, 1, 0), verts[i] + new Vector3d(1, -1, 0), 1, true);
                                var kw = Acad.AskKeyword($"Z 값 찾기 실패 ({verts[i].X:F2}, {verts[i].Y:F2}). [EL 선택·입력(E)/정점 건너뛰기(K)/종료(X)] <E>: ", new[] { "E", "K", "X" }, "E");
                                asked++;
                                if (kw == null || kw == "X") { stop = true; break; }
                                if (kw == "K") continue;
                                zs[i] = Acad.GetNumberFromTextOrInput("EL 문자 선택");
                            }
                            if (stop) break;
                            if (zs.All(z => z == null))
                            {
                                if (s.MoveFailed) { Acad.EnsureLayer(tr, s.FailLayer, 1); ent.UpgradeOpen(); ent.Layer = s.FailLayer; moved++; }
                                skipped++; continue;
                            }
                            zs = FillMissing(verts, zs);
                        }
                    }
                    if (ent is Line ln)
                    {
                        ln.UpgradeOpen();
                        ln.StartPoint = new Point3d(ln.StartPoint.X, ln.StartPoint.Y, zs[0].Value);
                        ln.EndPoint = new Point3d(ln.EndPoint.X, ln.EndPoint.Y, zs[1].Value);
                        if (s.ChangeLayer) ln.Layer = s.ResultLayer;
                        if (s.ResultColor >= 0 && s.ResultColor != 256) ln.ColorIndex = s.ResultColor;
                    }
                    else
                    {
                        var p3 = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(verts.Select((v, i) => new Point3d(v.X, v.Y, zs[i].Value)).ToArray()), closed);
                        p3.SetPropertiesFrom(ent);
                        if (s.ChangeLayer) p3.Layer = s.ResultLayer;
                        if (s.ResultColor >= 0 && s.ResultColor != 256) p3.ColorIndex = s.ResultColor;
                        Acad.Add(tr, p3);
                        if (s.DeleteOriginal) { ent.UpgradeOpen(); ent.Erase(); }
                    }
                    done++;
                }
                if (marked > 0) Acad.Write($"\n못 찾은 정점 {marked}곳에 원 표시 ('_CT3D_찾지못함').");
                if (moved > 0) Acad.Write($"\n모든 정점을 못 찾은 선 {moved}개 → '{s.FailLayer}' 레이어.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n3D 변환 {done}개" + (skipped > 0 ? $", Z 값을 못 찾아 건너뜀 {skipped}개" : "") + (asked > 0 ? $", 직접 지정 {asked}곳" : ""));
        }

        /// <summary>빈 Z는 앞뒤 찾은 정점 사이 거리 비율로, 끝쪽은 가장 가까운 값으로</summary>
        internal static List<double?> FillMissing(List<Point3d> v, List<double?> zs)
        {
            var path = v.Select(p => (p.X, p.Y)).ToList();
            var ch = SectionMath.Chainage(path);
            var known = zs.Select((z, i) => (ch[i], z)).Where(t => t.z != null).Select(t => (t.Item1, t.z.Value)).ToList();
            return zs.Select((z, i) => z ?? SectionMath.ZAt(known, Math.Max(known[0].Item1, Math.Min(known[known.Count - 1].Item1, ch[i])))).ToList();
        }

        // ── SVPO ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVPO", CommandFlags.Modal)]
        public void Offset3d()
        {
            const string code = "SVPO";
            var s = SettingsStore.Load<Offset3dSettings>(code);
            int n = 0;
            while (true)
            {
                var o = new PromptEntityOptions("\nOffset 대상 3D 폴리선 선택 또는 [설정 변경(S)]: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                o.SetRejectMessage("\n3D 폴리선을 선택하세요.");
                o.AddAllowedClass(typeof(Polyline3d), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (!Acad.IsConsole) SettingsDialog.Show(code, "현황 3D 폴리선 Offset", "Offset된 폴리선 정점에 점을 만들지, 레이어를 정합니다.", s, new[] { new DialogAction("go", "확인") });
                    SettingsStore.Save(code, s);
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var so = new PromptPointOptions("\n방향점 지정 (수직 방향은 점 지정 없이 엔터): ") { AllowNone = true };
                var sr = Acad.Ed.GetPoint(so);
                if (sr.Status != PromptStatus.OK && sr.Status != PromptStatus.None) break;
                bool vertical = sr.Status == PromptStatus.None;
                var side = vertical ? Point3d.Origin : sr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                if (!vertical)
                {
                    var d = Acad.GetDouble($"Offset 거리 입력 <{Acad.Fmt(s.Distance, 3)}>: ", s.Distance, false);
                    if (d == null) break;
                    s.Distance = d.Value;
                }

                // Z: 상대(기억) / 상대 문자(T, R 전까지 유지) / 절대(A, 이번 한 번)
                bool absZ = false;
                double dz = s.DeltaZ;
                bool cancel = false;
                while (true)
                {
                    if (s.ZFromText)
                    {
                        var no = new PromptEntityOptions("\n상대 Z 값 문자 선택 또는 [상대 Z 값 입력(R)/절대 Z 값 입력(A)]: ") { AllowNone = true, AppendKeywordsToMessage = false };
                        no.Keywords.Add("R"); no.Keywords.Add("A");
                        var nr = Acad.Ed.GetEntity(no);
                        if (nr.Status == PromptStatus.Keyword)
                        {
                            if (nr.StringResult == "R") { s.ZFromText = false; continue; }
                            var av = Acad.GetDouble("절대 Z 값 입력: ", s.DeltaZ, true);
                            if (av == null) { cancel = true; break; }
                            absZ = true; dz = av.Value; break;
                        }
                        if (nr.Status == PromptStatus.None) { dz = s.DeltaZ; break; }
                        if (nr.Status != PromptStatus.OK) { cancel = true; break; }
                        string str = null;
                        using (var tr0 = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        {
                            var ob = tr0.GetObject(nr.ObjectId, OpenMode.ForRead);
                            str = ob is DBText dt ? dt.TextString : ob is MText mt ? mt.Text : null;
                        }
                        var val = SectionMath.LastNumber(str ?? "");
                        if (val == null) { Acad.Write("\n숫자가 있는 문자를 선택하세요."); continue; }
                        dz = s.DeltaZ = val.Value; break;
                    }
                    var zo = new PromptDoubleOptions($"\n증감 상대 Z 값 입력 또는 [상대 Z 값 문자 선택(T)/절대 Z 값 입력(A)/두 EL 문자 차이(D)] <{Acad.Fmt(s.DeltaZ, 3)}>: ")
                    { AllowNone = true, AllowNegative = true, AppendKeywordsToMessage = false, DefaultValue = s.DeltaZ, UseDefaultValue = true };
                    zo.Keywords.Add("T"); zo.Keywords.Add("A"); zo.Keywords.Add("D");
                    var zr = Acad.Ed.GetDouble(zo);
                    if (zr.Status == PromptStatus.Keyword)
                    {
                        if (zr.StringResult == "T") { s.ZFromText = true; continue; }
                        if (zr.StringResult == "A")
                        {
                            var av = Acad.GetDouble("절대 Z 값 입력: ", s.DeltaZ, true);
                            if (av == null) { cancel = true; break; }
                            absZ = true; dz = av.Value; break;
                        }
                        var a = Acad.GetNumberFromTextOrInput("기준(원래) EL 문자 선택");
                        if (a == null) { cancel = true; break; }
                        var b = Acad.GetNumberFromTextOrInput("Offset 위치 EL 문자 선택");
                        if (b == null) { cancel = true; break; }
                        dz = s.DeltaZ = b.Value - a.Value;
                        Acad.Write($"\n상대 Z = {Acad.Fmt(dz, 3)}");
                        break;
                    }
                    if (zr.Status == PromptStatus.OK) { dz = s.DeltaZ = zr.Value; break; }
                    if (zr.Status == PromptStatus.None) { dz = s.DeltaZ; break; }
                    cancel = true; break;
                }
                if (cancel) break;
                SettingsStore.Save(code, s);

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var pl = (Polyline3d)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    var v = TerrainSource.Vertices(pl, tr, out _, out bool closed);
                    var xy = v.Select(p => (p.X, p.Y)).ToList();
                    var off = vertical ? xy.Select(q => (x: q.X, y: q.Y)).ToList() : SectionMath.OffsetMiter(xy, SectionMath.IsLeft(xy, side.X, side.Y) ? s.Distance : -s.Distance, closed);
                    var pts = off.Select((p, i) => new Point3d(p.x, p.y, absZ ? dz : v[i].Z + dz)).ToArray();
                    var np = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(pts), closed);
                    np.SetPropertiesFrom(pl);
                    if (!string.IsNullOrWhiteSpace(s.Layer)) { Acad.EnsureLayer(tr, s.Layer.Trim(), 7); np.Layer = s.Layer.Trim(); }
                    Acad.Add(tr, np);
                    if (s.MakePoints)
                    {
                        Acad.EnsureLayer(tr, s.PointLayer, 7);
                        Acad.EnsureVisiblePoints();
                        foreach (var q in pts) Acad.Add(tr, new DBPoint(q), s.PointLayer);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n3D 폴리선 Offset {n}개");
        }

        // ── SVU ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVU", CommandFlags.Modal)]
        public void SiteUtil()
        {
            const string code = "SVU";
            var s = SettingsStore.Load<SiteUtilSettings>(code);
            var key = SettingsDialog.Show(code, "현황 정리 유틸", "현황도의 담장·구조물, 법면, 건물, 명칭, 배수 상세, 물 방향을 그립니다.", s,
                new[]
                {
                    new DialogAction("FENCE", "펜스"), new DialogAction("WALL", "담장"), new DialogAction("RET", "옹벽"), new DialogAction("STONE", "석축"),
                    new DialogAction("SLOPE", "법면 표시"), new DialogAction("BLD", "건물 (세 점)"), new DialogAction("BLD2", "건물 (대각 두 점)"),
                    new DialogAction("CROSS", "십자선 회전"), new DialogAction("BNAME", "건물 명칭"), new DialogAction("FNAME", "시설 명칭"),
                    new DialogAction("PIPE", "배수관 상세"), new DialogAction("CULV", "암거 상세"), new DialogAction("WATER", "물 방향"),
                });
            if (key == null) return;
            SettingsStore.Save(code, s);
            switch (key)
            {
                case "FENCE": WallSymbols(s, WallKind.Fence); break;
                case "WALL": WallSymbols(s, WallKind.Wall); break;
                case "RET": WallSymbols(s, WallKind.Retaining); break;
                case "STONE": StoneWall(s); break;
                case "BLD2": BuildingDiagonal(s); break;
                case "CROSS": CrossRotate(); break;
                case "PIPE": DrainDetail(s, false); break;
                case "CULV": DrainDetail(s, true); break;
                case "SLOPE": Slope(s); break;
                case "BLD": Building(s); break;
                case "BNAME": Names(s, s.BuildingNames, "건물 명칭"); break;
                case "FNAME": Names(s, s.FacilityNames, "시설 명칭"); break;
                case "WATER": Water(s); break;
            }
        }

        private static void Slope(SiteUtilSettings s)
        {
            int n = 0;
            while (true)
            {
                var top = Acad.PickCurve("법면 상단선 선택 (끝내려면 엔터): ", true);
                if (top.IsNull) break;
                var bot = Acad.PickCurve("법면 하단선 선택: ");
                if (bot.IsNull) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.SlopeLayer, 3);
                    var a = (Curve)tr.GetObject(top, OpenMode.ForRead);
                    var b = (Curve)tr.GetObject(bot, OpenMode.ForRead);
                    double len = a.GetDistanceAtParameter(a.EndParam), step = Math.Max(0.01, s.SlopeInterval);
                    int k = 0;
                    for (double d = 0; d <= len + 1e-9; d += step, k++)
                    {
                        var p = a.GetPointAtDist(Math.Min(d, len));
                        var q = b.GetClosestPointTo(p, Vector3d.ZAxis, false);
                        var e = k % 2 == 0 ? q : p + (q - p) * s.ShortRatio;
                        Acad.AddLine(tr, new Point3d(p.X, p.Y, 0), new Point3d(e.X, e.Y, 0), s.SlopeLayer);
                        n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n법면 표시선 {n}개");
        }

        private static void Building(SiteUtilSettings s)
        {
            int n = 0;
            while (true)
            {
                var p1 = Acad.GetPoint("건물 첫 번째 모서리 지정 (끝내려면 엔터): ");
                if (p1 == null) break;
                var p2 = Acad.GetPoint("두 번째 모서리 지정 (한 변): ", p1);
                if (p2 == null) break;
                var p3 = Acad.GetPoint("반대쪽 변 위의 점 지정 (깊이): ", p2);
                if (p3 == null) break;
                var u = (p2.Value - p1.Value); u = new Vector3d(u.X, u.Y, 0);
                if (u.Length < 1e-9) continue;
                var nrm = u.GetNormal().RotateBy(Math.PI / 2, Vector3d.ZAxis);
                double depth = (p3.Value - p1.Value).DotProduct(nrm);
                var a = new Point2d(p1.Value.X, p1.Value.Y);
                var b = new Point2d(p2.Value.X, p2.Value.Y);
                var off = s.BuildingRight ? new Vector2d(nrm.X * depth, nrm.Y * depth)
                    : new Vector2d(p3.Value.X - p2.Value.X, p3.Value.Y - p2.Value.Y);   // 세 번째 점에 맞춘 평행사변형
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.BuildingLayer, 7);
                    var id = Acad.AddPolyline(tr, new[] { a, b, b + off, a + off }, s.BuildingLayer);
                    ((Polyline)tr.GetObject(id, OpenMode.ForWrite)).Closed = true;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n건물 {n}개");
        }

        private static void Names(SiteUtilSettings s, string list, string title)
        {
            var items = list.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            if (items.Count == 0) { Acad.Write("\n설정에 명칭 목록을 입력하세요."); return; }
            int n = 0;
            while (true)
            {
                int k = items.Count == 1 ? 0 : ListPicker.ChooseOne(title + " 선택", items);
                if (k < 0) break;
                bool any = false;
                while (true)
                {
                    var p = Acad.GetPoint($"'{items[k]}' 쓸 위치 지정 (다른 명칭은 엔터): ");
                    if (p == null) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        Acad.EnsureLayer(tr, s.NameLayer, 2);
                        Acad.AddText(tr, new Point3d(p.Value.X, p.Value.Y, 0), s.NameHeight, items[k], s.NameLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    any = true; n++;
                }
                if (!any || Acad.IsConsole) break;
            }
            Acad.Write($"\n명칭 {n}개");
        }

        // ── 담장·구조물 ──

        /// <summary>선 선택 또는 [선 그리기(D)] — 그린 선은 구조물 레이어에 남는다</summary>
        private static ObjectId PickOrDrawCurve(string what, SiteUtilSettings s, ref bool draw)
        {
            while (true)
            {
                if (!draw)
                {
                    var o = new PromptEntityOptions($"\n{what} 선 선택 또는 [선 그리기(D)] (끝내려면 엔터): ") { AllowNone = true, AppendKeywordsToMessage = false };
                    o.Keywords.Add("D");
                    o.SetRejectMessage("\n선·폴리선·호를 선택하세요.");
                    o.AddAllowedClass(typeof(Curve), false);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword) { draw = true; continue; }
                    return r.Status == PromptStatus.OK ? r.ObjectId : ObjectId.Null;
                }
                var pts = new List<Point2d>();
                while (true)
                {
                    var po = new PromptPointOptions(pts.Count == 0 ? $"\n{what} 시작점 지정 또는 [선 선택(S)] (끝내려면 엔터): " : "\n다음 점 (끝내려면 엔터): ") { AllowNone = true, AppendKeywordsToMessage = false };
                    if (pts.Count == 0) po.Keywords.Add("S");
                    else { po.UseBasePoint = true; po.BasePoint = new Point3d(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, 0); }
                    var pr = Acad.Ed.GetPoint(po);
                    if (pr.Status == PromptStatus.Keyword) { draw = false; break; }
                    if (pr.Status != PromptStatus.OK) break;
                    var w = pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    pts.Add(new Point2d(w.X, w.Y));
                }
                if (!draw) continue;
                if (pts.Count < 2) return ObjectId.Null;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.SymbolLayer, 7);
                    var id = Acad.AddPolyline(tr, pts, s.SymbolLayer);
                    tr.Commit();
                    return id;
                }
            }
        }

        /// <summary>펜스(×), 담장(두 줄 + 가로 막대), 옹벽(한쪽 빗금) — 선을 따라 간격마다</summary>
        private static void WallSymbols(SiteUtilSettings s, WallKind kind)
        {
            string name = kind == WallKind.Fence ? "펜스" : kind == WallKind.Wall ? "담장" : "옹벽";
            bool draw = false;
            int n = 0;
            while (true)
            {
                var id = PickOrDrawCurve(name, s, ref draw);
                if (id.IsNull) break;
                double sideSign = 1;
                if (kind != WallKind.Fence)
                {
                    var sp = Acad.GetPoint(kind == WallKind.Retaining ? "옹벽 표기 방향(흙 쪽) 지정: " : "담장 두께 방향 지정: ");
                    if (sp == null) break;
                    using (var tr0 = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var c0 = (Curve)tr0.GetObject(id, OpenMode.ForRead);
                        var cp = c0.GetClosestPointTo(sp.Value, Vector3d.ZAxis, false);
                        var tg = c0.GetFirstDerivative(c0.GetParameterAtPoint(cp));
                        var rel = sp.Value - cp;
                        sideSign = (tg.X * rel.Y - tg.Y * rel.X) >= 0 ? 1 : -1;   // 진행 왼쪽 = +
                    }
                }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    string layer = s.SymbolLayerFromObject ? c.Layer : s.SymbolLayer;
                    Acad.EnsureLayer(tr, layer, 7);
                    double len = c.GetDistanceAtParameter(c.EndParam), step = Math.Max(0.01, s.SymbolInterval), h = Math.Max(0.01, s.SymbolSize);
                    if (kind == WallKind.Wall)
                        foreach (Entity o in c.GetOffsetCurves(sideSign * h)) { o.SetPropertiesFrom(c); Acad.Add(tr, o, layer); }
                    for (double d = kind == WallKind.Fence ? step / 2 : 0; d <= len + 1e-9; d += step)
                    {
                        var pt = c.GetPointAtDist(Math.Min(d, len));
                        var tg = c.GetFirstDerivative(c.GetParameterAtPoint(pt));
                        var u = new Vector3d(tg.X, tg.Y, 0); if (u.Length < 1e-12) continue; u = u.GetNormal();
                        var nv = new Vector3d(-u.Y, u.X, 0) * sideSign;
                        var p0 = new Point3d(pt.X, pt.Y, 0);
                        if (kind == WallKind.Fence)
                        {
                            var a = (u + nv) * (h / 2); var b = (u - nv) * (h / 2);
                            Acad.AddLine(tr, p0 - a, p0 + a, layer);
                            Acad.AddLine(tr, p0 - b, p0 + b, layer);
                        }
                        else if (kind == WallKind.Wall) Acad.AddLine(tr, p0, p0 + nv * h, layer);
                        else Acad.AddLine(tr, p0, p0 + (nv - u * 0.5) * h, layer);
                        n++;
                    }
                    tr.Commit();
                }
            }
            Acad.Write($"\n{name} 표기 {n}개");
        }

        /// <summary>석축: 첫 번째 선 점 → 두 번째 선 점(방향) 사이 V 표기, 또는 [지정 거리 연속(O)]으로 두 선 사이 간격마다</summary>
        private static void StoneWall(SiteUtilSettings s)
        {
            double tanHalf = Math.Tan(Math.Max(5, Math.Min(80, s.StoneAngle)) * Math.PI / 360);
            void Mark(Transaction tr, Point3d a, Point3d b, string layer)
            {
                var w = b - a; w = new Vector3d(w.X, w.Y, 0);
                if (w.Length < 1e-9) return;
                var side = new Vector3d(-w.Y, w.X, 0).GetNormal() * (w.Length * tanHalf);
                var a0 = new Point3d(a.X, a.Y, 0);
                Acad.AddLine(tr, a0, a0 + w + side, layer);
                Acad.AddLine(tr, a0, a0 + w - side, layer);
            }
            int n = 0;
            while (true)
            {
                var o = new PromptPointOptions("\n석축 첫 번째 선 점 지정 또는 [지정 거리 연속 그리기(O)] (끝내려면 엔터): ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("O");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var top = Acad.PickCurve("석축 첫 번째(상단) 선 선택: ");
                    if (top.IsNull) break;
                    var bot = Acad.PickCurve("석축 두 번째(하단) 선 선택: ");
                    if (bot.IsNull) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var a = (Curve)tr.GetObject(top, OpenMode.ForRead);
                        var b = (Curve)tr.GetObject(bot, OpenMode.ForRead);
                        string layer = s.SymbolLayerFromObject ? a.Layer : s.SymbolLayer;
                        Acad.EnsureLayer(tr, layer, 7);
                        double len = a.GetDistanceAtParameter(a.EndParam), step = Math.Max(0.01, s.SymbolInterval);
                        for (double d = step / 2; d <= len + 1e-9; d += step)
                        {
                            var p = a.GetPointAtDist(Math.Min(d, len));
                            Mark(tr, p, b.GetClosestPointTo(p, Vector3d.ZAxis, false), layer);
                            n++;
                        }
                        tr.Commit();
                    }
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var p1 = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                var p2 = Acad.GetPoint("석축 두 번째 선 및 방향점 지정: ", p1);
                if (p2 == null) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.SymbolLayer, 7);
                    Mark(tr, p1, p2.Value, s.SymbolLayer);
                    tr.Commit();
                }
                n++;
            }
            Acad.Write($"\n석축 표기 {n}개");
        }

        // ── 건물 ──

        /// <summary>대각 두 점 + 건물 방향(기본 = 지난 방향, [방향 지정(A)])으로 사각형</summary>
        private static void BuildingDiagonal(SiteUtilSettings s)
        {
            double ang = 0;
            int n = 0;
            while (true)
            {
                var o = new PromptPointOptions($"\n건물 대각 첫 점 지정 또는 [건물 방향 지정(A)] (방향 {ang * 180 / Math.PI:0.##}°, 끝내려면 엔터): ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("A");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var a1 = Acad.GetPoint("건물 한 변의 첫 점: ");
                    if (a1 == null) break;
                    var a2 = Acad.GetPoint("같은 변의 두 번째 점: ", a1);
                    if (a2 == null) break;
                    ang = Math.Atan2(a2.Value.Y - a1.Value.Y, a2.Value.X - a1.Value.X);
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var p1 = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                var p2 = Acad.GetPoint("대각 반대 점 지정: ", p1);
                if (p2 == null) break;
                var u = new Vector2d(Math.Cos(ang), Math.Sin(ang)); var v = new Vector2d(-u.Y, u.X);
                var d = new Vector2d(p2.Value.X - p1.X, p2.Value.Y - p1.Y);
                var a = new Point2d(p1.X, p1.Y);
                var pts = new[] { a, a + u * d.DotProduct(u), a + d, a + v * d.DotProduct(v) };
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.BuildingLayer, 7);
                    ((Polyline)tr.GetObject(Acad.AddPolyline(tr, pts, s.BuildingLayer), OpenMode.ForWrite)).Closed = true;
                    tr.Commit();
                }
                n++;
            }
            Acad.Write($"\n건물 {n}개");
        }

        /// <summary>두 점 방향으로 십자선(SNAPANG) 회전 + 직교 켜기. 엔터면 0°로 되돌림</summary>
        private static void CrossRotate()
        {
            var a = Acad.GetPoint("십자선 방향 첫 점 지정 (엔터 = 0°로 되돌림): ");
            if (a == null)
            {
                Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("SNAPANG", 0.0);
                Acad.Write("\n십자선 방향 0°.");
                return;
            }
            var b = Acad.GetPoint("두 번째 점 지정: ", a);
            if (b == null) return;
            double ang = Math.Atan2(b.Value.Y - a.Value.Y, b.Value.X - a.Value.X);
            if (ang < 0) ang += 2 * Math.PI;
            Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("SNAPANG", ang);
            Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("ORTHOMODE", 1);
            Acad.Write($"\n십자선 {ang * 180 / Math.PI:0.###}° 회전, 직교 켬. 되돌리려면 다시 실행해 엔터.");
        }

        // ── 배수 상세 ──

        /// <summary>EL 문자 또는 Z 값 점 선택 (없으면 엔터 = null, ESC = NaN)</summary>
        private static double? PickElObject(string msg)
        {
            while (true)
            {
                var o = new PromptEntityOptions($"\n{msg} (없으면 엔터): ") { AllowNone = true };
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.None) return null;
                if (r.Status != PromptStatus.OK) return double.NaN;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ob = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (ob is DBPoint dp) return dp.Position.Z;
                    var str = ob is DBText dt ? dt.TextString : ob is MText mt ? mt.Text : null;
                    var v = SectionMath.LastNumber(str ?? "");
                    if (v != null) return v;
                }
                Acad.Write("\n숫자 문자 또는 Z 값이 있는 점을 선택하세요.");
            }
        }

        /// <summary>배수관(원 + Φ) / 암거(사각 + B×H) 상세 — 지시선, 유입·유출 EL</summary>
        private static void DrainDetail(SiteUtilSettings s, bool culvert)
        {
            int n = 0;
            while (true)
            {
                var start = Acad.GetPoint("지시선 시작점 지정 (끝내려면 엔터): ");
                if (start == null) break;
                string spec;
                if (culvert)
                {
                    var b = Acad.GetDouble("암거 폭 B (m): ", 2, false); if (b == null) break;
                    var h = Acad.GetDouble("암거 높이 H (m): ", 2, false); if (h == null) break;
                    spec = $"{Acad.Fmt(b.Value, 2)}×{Acad.Fmt(h.Value, 2)}";
                    if (s.CulvertT)
                    {
                        var tt = Acad.GetString("상단 두께 T (m, 없으면 엔터): ")?.Trim();
                        if (!string.IsNullOrEmpty(tt)) spec += $" (T={tt})";
                    }
                }
                else
                {
                    var dmm = Acad.GetDouble("관경 입력 (mm): ", 600, false); if (dmm == null) break;
                    spec = "%%c" + Acad.Fmt(dmm.Value, 0);
                }
                var elIn = PickElObject("유입 EL 문자 또는 Z값 점 선택");
                if (elIn.HasValue && double.IsNaN(elIn.Value)) break;
                var elOut = PickElObject("유출 EL 문자 또는 Z값 점 선택");
                if (elOut.HasValue && double.IsNaN(elOut.Value)) break;
                var ins = Acad.GetPoint("상세를 삽입할 점 지정: ", start);
                if (ins == null) break;
                double k = Math.Max(0.1, s.DrainSize), th = k * 0.5;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.DrainLayer, 5);
                    var c = ins.Value;
                    Point3d edge;
                    if (culvert)
                    {
                        double w = k * 1.6, hh = k * 1.1;
                        var pl = Acad.AddPolyline(tr, new[] { new Point2d(c.X - w / 2, c.Y - hh / 2), new Point2d(c.X + w / 2, c.Y - hh / 2), new Point2d(c.X + w / 2, c.Y + hh / 2), new Point2d(c.X - w / 2, c.Y + hh / 2) }, s.DrainLayer);
                        ((Polyline)tr.GetObject(pl, OpenMode.ForWrite)).Closed = true;
                        var dir = (start.Value - c); dir = new Vector3d(dir.X, dir.Y, 0);
                        edge = dir.Length > 1e-9 ? c + dir.GetNormal() * (Math.Min(w, hh) / 2) : c;
                    }
                    else
                    {
                        Acad.Add(tr, new Circle(c, Vector3d.ZAxis, k * 0.6), s.DrainLayer);
                        var dir = (start.Value - c); dir = new Vector3d(dir.X, dir.Y, 0);
                        edge = dir.Length > 1e-9 ? c + dir.GetNormal() * (k * 0.6) : c;
                    }
                    Acad.AddLine(tr, new Point3d(start.Value.X, start.Value.Y, 0), new Point3d(edge.X, edge.Y, 0), s.DrainLayer);
                    Acad.AddText(tr, c, th, spec, s.DrainLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    double tx = c.X + k * (culvert ? 1.0 : 0.8);
                    if (elIn.HasValue) Acad.AddText(tr, new Point3d(tx, c.Y + th * 0.3, 0), th * 0.8, "유입 EL=" + Acad.Fmt(elIn.Value, 3), s.DrainLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                    if (elOut.HasValue) Acad.AddText(tr, new Point3d(tx, c.Y - th * 0.3, 0), th * 0.8, "유출 EL=" + Acad.Fmt(elOut.Value, 3), s.DrainLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n{(culvert ? "암거" : "배수관")} 상세 {n}개");
        }

        private static void Water(SiteUtilSettings s)
        {
            int n = 0;
            while (true)
            {
                var a = Acad.GetPoint("물 방향 첫 번째 점 지정 (끝내려면 엔터): ");
                if (a == null) break;
                var b = Acad.GetPoint("두 번째 점 지정 (흐르는 쪽): ", a);
                if (b == null) break;
                var u = new Vector2d(b.Value.X - a.Value.X, b.Value.Y - a.Value.Y);
                if (u.Length < 1e-9) continue;
                u = u.GetNormal();
                var mid = new Point2d((a.Value.X + b.Value.X) / 2, (a.Value.Y + b.Value.Y) / 2) + u.RotateBy(Math.PI / 2) * s.WaterOffset;
                double L = s.WaterSize;
                var tail = mid - u * (L / 2);
                var neck = mid + u * (L * 0.1);
                var tip = mid + u * (L / 2);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.WaterLayer, 5);
                    var pl = new Polyline();
                    pl.AddVertexAt(0, tail, 0, 0, 0);
                    pl.AddVertexAt(1, neck, 0, L * 0.3, 0);
                    pl.AddVertexAt(2, tip, 0, 0, 0);
                    Acad.Add(tr, pl, s.WaterLayer);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n물 방향 {n}개");
        }
    }
}
