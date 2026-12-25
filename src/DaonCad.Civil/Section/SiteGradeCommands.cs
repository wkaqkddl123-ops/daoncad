using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Pipe;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.SiteGradeCommands))]

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 단지 다단설계 원스톱 마법사 명령어 (SITEGRADE)
    /// CivilPro 단지설계 워크플로우 반영
    /// </summary>
    public static class SiteGradeCommands
    {
        [CommandMethod("DAONCAD", "SITEGRADE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public static void SiteGrade()
        {
            var peo = new PromptEntityOptions("\n단지 경계선(닫힌 폴리선) 선택: ");
            peo.SetRejectMessage("\n닫힌 폴리선만 선택할 수 있습니다.");
            peo.AddAllowedClass(typeof(Polyline), exactMatch: true);

            var res = Acad.Ed.GetEntity(peo);
            if (res.Status != PromptStatus.OK) return;

            var sitePts = new List<Pt2>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pline = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Polyline;
                if (pline == null || !pline.Closed || pline.NumberOfVertices < 3)
                {
                    Acad.Write("\n[오류] 3개 이상의 정점을 가진 닫힌 폴리선이어야 합니다.");
                    return;
                }
                for (int i = 0; i < pline.NumberOfVertices; i++)
                {
                    var pt = pline.GetPoint2dAt(i);
                    sitePts.Add(new Pt2(pt.X, pt.Y));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            var p = new SiteGradeParams();

            // 1. 계획고 유형 선택
            var kw = Acad.AskKeyword("\n계획고 유형 선택 [수평면(F)/경사면(S)] <F>: ", new[] { "F", "S" }, "F");
            if (kw == "S")
            {
                p.Kind = SiteGradeKind.Sloped;
                p.BaseElev = Acad.GetDouble("\n기준점 계획고 EL(m) <50.0>: ", 50.0, false) ?? 50.0;
                p.SlopeXPercent = Acad.GetDouble("\nX방향 경사 구배(%) <1.0>: ", 1.0, false) ?? 1.0;
                p.SlopeYPercent = Acad.GetDouble("\nY방향 경사 구배(%) <0.0>: ", 0.0, false) ?? 0.0;
            }
            else
            {
                p.Kind = SiteGradeKind.Flat;
                p.BaseElev = Acad.GetDouble("\n수평 계획고 EL(m) <50.0>: ", 50.0, false) ?? 50.0;
            }

            // 2. 자연지반고 및 사면 제원
            p.NaturalGroundElev = Acad.GetDouble("\n평균 자연지반고 EL(m) <45.0>: ", 45.0, false) ?? 45.0;
            p.CutSlope = Acad.GetDouble("\n깎기(절토) 구배 1:N <1.0>: ", 1.0, false) ?? 1.0;
            p.FillSlope = Acad.GetDouble("\n쌓기(성토) 구배 1:N <1.5>: ", 1.5, false) ?? 1.5;
            p.BermHeight = Acad.GetDouble("\n소단 설치 기준높이(m) <5.0>: ", 5.0, false) ?? 5.0;
            p.BermWidth = Acad.GetDouble("\n소단 폭(m) <1.0>: ", 1.0, false) ?? 1.0;

            // 3. 연산 수행
            var result = SiteGradeEngine.Calculate(sitePts, p);

            // 4. CAD 도면 작도
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, "DC-사면-법면외곽", 4); // 시안
                Acad.EnsureLayer(tr, "DC-사면-소단선", 6);   // 마젠타
                Acad.EnsureLayer(tr, "DC-사면-해칭선", 2);   // 노랑
                Acad.EnsureLayer(tr, "DC-사면-토공문자", 7); // 흰색

                var btr = tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite) as BlockTableRecord;
                if (btr != null)
                {
                    // 법면 외곽선 (Daylight line)
                    if (result.DaylightPolygon.Count > 2)
                    {
                        var plDl = new Polyline();
                        for (int i = 0; i < result.DaylightPolygon.Count; i++)
                        {
                            var pt = result.DaylightPolygon[i];
                            plDl.AddVertexAt(i, new Point2d(pt.X, pt.Y), 0, 0, 0);
                        }
                        plDl.Closed = true;
                        plDl.Layer = "DC-사면-법면외곽";
                        btr.AppendEntity(plDl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, plDl, true);
                    }

                    // 소단선
                    foreach (var berm in result.BermPolygons)
                    {
                        if (berm.Count > 2)
                        {
                            var plBerm = new Polyline();
                            for (int i = 0; i < berm.Count; i++)
                            {
                                plBerm.AddVertexAt(i, new Point2d(berm[i].X, berm[i].Y), 0, 0, 0);
                            }
                            plBerm.Closed = true;
                            plBerm.Layer = "DC-사면-소단선";
                            btr.AppendEntity(plBerm);
                            global::DaonCad.Core.AnnotationFont.Register(tr, plBerm, true);
                        }
                    }

                    // 사면 빗금선
                    foreach (var h in result.SlopeHatches)
                    {
                        var line = new Line(new Point3d(h.Start.X, h.Start.Y, 0), new Point3d(h.End.X, h.End.Y, 0))
                        {
                            Layer = "DC-사면-해칭선"
                        };
                        btr.AppendEntity(line);
                        global::DaonCad.Core.AnnotationFont.Register(tr, line, true);
                    }

                    // 부지 중심 토공량 텍스트
                    double cx = sitePts.Average(pt => pt.X);
                    double cy = sitePts.Average(pt => pt.Y);
                    var txt = new DBText
                    {
                        Position = new Point3d(cx, cy, 0),
                        Height = 2.5,
                        TextString = $"[단지설계] {result.SummaryText}",
                        Layer = "DC-사면-토공문자"
                    };
                    btr.AppendEntity(txt);
                    global::DaonCad.Core.AnnotationFont.Register(tr, txt, true);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            // 5. 완료 안내
            Acad.Write($"\n[단지 다단설계 완료] {result.SummaryText}");
            Acad.Write($"\n - 법면 외곽선: {result.DaylightPolygon.Count}개 정점 작도 완료");
            Acad.Write($"\n - 소단 단수: {result.BermPolygons.Count}단 생성, 사면 빗금선: {result.SlopeHatches.Count}개 배치 완료.");
        }
    }
}
