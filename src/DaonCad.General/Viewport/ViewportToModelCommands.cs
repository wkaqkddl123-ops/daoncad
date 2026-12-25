using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Vp.ViewportToModelCommands))]

namespace DaonCad.General.Vp
{
    public sealed class VpToModelSettings
    {
        [Setting("모형 공간에 뷰포트 경계 폴리선 생성", "경계선")]
        public bool CreateBoundary { get; set; } = true;

        [Setting("뷰포트 경계선 레이어", "경계선", Pick = PickKind.Layer)]
        public string BoundaryLayer { get; set; } = "DAON_VP_BOUNDARY";

        [Setting("선택한 배치 객체를 모형 공간으로 복제", "객체 변환")]
        public bool CopyEntities { get; set; } = true;
    }

    /// <summary>
    /// 배치(Layout) 뷰포트에 보이는 영역을 1:1 모형 공간으로 오차 없이 변환/경계 생성 (VPTOMODEL)
    /// </summary>
    public sealed class ViewportToModelCommands
    {
        [CommandMethod("DAONCAD", "VPTOMODEL", CommandFlags.Modal)]
        public void VpToModel()
        {
            var doc = Acad.Doc;
            if (doc == null) return;
            var db = doc.Database;
            var ed = doc.Editor;

            // 1. 현재 공간이 모형인지 확인 (배치 공간이어야 함)
            if (db.TileMode)
            {
                Acad.Write("\n[VPTOMODEL] 이 명령은 배치(PaperSpace) 공간에서 실행해야 합니다.");
                return;
            }

            var s = SettingsStore.Load<VpToModelSettings>("VPTOMODEL");
            if (!Acad.IsConsole)
            {
                var dlg = SettingsDialog.Show("VPTOMODEL", "배치 뷰포트 모형공간 변환",
                    "배치 뷰포트의 실제 1:1 모형 공간 경계를 생성하고, 배치에 작성된 주석/객체를 모형 공간으로 정확히 복제합니다.",
                    s, new[] { new DialogAction("ok", "실행") });
                if (dlg == null) return;
            }

            // 2. 뷰포트 선택
            var peo = new PromptEntityOptions("\n대상 뷰포트(Viewport)를 선택하세요: ");
            peo.SetRejectMessage("\n뷰포트 객체만 선택할 수 있습니다.");
            peo.AddAllowedClass(typeof(AcViewport), true);

            var per = ed.GetEntity(peo);
            if (per.Status != PromptStatus.OK) return;

            VpTransformParam param;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var vp = tr.GetObject(per.ObjectId, OpenMode.ForRead) as AcViewport;
                if (vp == null)
                {
                    Acad.Write("\n유효한 뷰포트가 아닙니다.");
                    return;
                }

                // 뷰포트가 비활성화되어 있거나 전체 시트 뷰포트(number == 1)인 경우
                if (vp.Number == 1)
                {
                    Acad.Write("\n도면 배치 전체 뷰포트가 아닌 내부 도면 뷰포트를 선택하세요.");
                    return;
                }

                param = new VpTransformParam(
                    vp.CenterPoint.X, vp.CenterPoint.Y,
                    vp.Width, vp.Height,
                    vp.ViewCenter.X, vp.ViewCenter.Y,
                    vp.CustomScale, vp.TwistAngle
                );

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            // 3. 모형 공간에 경계 사각형 생성
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                if (s.CreateBoundary)
                {
                    EnsureLayer(db, tr, s.BoundaryLayer, 3); // 초록색

                    var corners = ViewportToModelEngine.GetModelBoundaryCorners(param);
                    var pl = new Polyline(4);
                    for (int i = 0; i < 4; i++)
                    {
                        pl.AddVertexAt(i, new Point2d(corners[i].x, corners[i].y), 0, 0, 0);
                    }
                    pl.Closed = true;
                    pl.Layer = s.BoundaryLayer;

                    ms.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    Acad.Write($"\n[VPTOMODEL] 모형 공간에 뷰포트 경계 폴리선 생성 완료 (축척 1:{Math.Round(param.ScaleFactor):F0})");
                }

                // 4. 배치 공간 객체 선택 및 모형 공간 복제
                if (s.CopyEntities)
                {
                    var pso = new PromptSelectionOptions
                    {
                        MessageForAdding = "\n모형 공간으로 복제할 배치 객체(문자, 치수, 블록 등)를 선택하세요 (엔터 시 건너뜀): "
                    };
                    var selRes = ed.GetSelection(pso);
                    if (selRes.Status == PromptStatus.OK && selRes.Value != null && selRes.Value.Count > 0)
                    {
                        int copied = 0;
                        double scale = param.ScaleFactor;
                        double rot = param.TwistAngleRad;

                        foreach (SelectedObject so in selRes.Value)
                        {
                            if (so == null || so.ObjectId == per.ObjectId) continue; // 뷰포트 자체는 제외
                            var ent = tr.GetObject(so.ObjectId, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;

                            var clone = ent.Clone() as Entity;
                            if (clone == null) continue;

                            if (clone is DBText dbt)
                            {
                                var (mx, my) = ViewportToModelEngine.PaperToModel(param, dbt.Position.X, dbt.Position.Y);
                                dbt.Position = new Point3d(mx, my, 0);
                                dbt.Height *= scale;
                                dbt.Rotation += rot;
                            }
                            else if (clone is MText mt)
                            {
                                var (mx, my) = ViewportToModelEngine.PaperToModel(param, mt.Location.X, mt.Location.Y);
                                mt.Location = new Point3d(mx, my, 0);
                                mt.TextHeight *= scale;
                                mt.Rotation += rot;
                            }
                            else if (clone is BlockReference br)
                            {
                                var (mx, my) = ViewportToModelEngine.PaperToModel(param, br.Position.X, br.Position.Y);
                                br.Position = new Point3d(mx, my, 0);
                                br.ScaleFactors = new Scale3d(br.ScaleFactors.X * scale, br.ScaleFactors.Y * scale, br.ScaleFactors.Z * scale);
                                br.Rotation += rot;
                            }
                            else
                            {
                                // 일반 선, 폴리선 등은 기하 변환 적용
                                var matScale = Matrix3d.Scaling(scale, Point3d.Origin);
                                var matRot = Matrix3d.Rotation(rot, Vector3d.ZAxis, Point3d.Origin);
                                var matDisp = Matrix3d.Displacement(new Vector3d(param.ViewCenterX - param.PaperCenterX * scale,
                                                                                 param.ViewCenterY - param.PaperCenterY * scale, 0));
                                clone.TransformBy(matDisp * matRot * matScale);
                            }

                            ms.AppendEntity(clone);
                            global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                            copied++;
                        }

                        Acad.Write($"\n[VPTOMODEL] 배치 객체 {copied}개를 모형 공간 1:1 위치로 복제 완료했습니다.");
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private static void EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(layerName))
            {
                lt.UpgradeOpen();
                var ltr = new LayerTableRecord
                {
                    Name = layerName,
                    Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, colorIndex)
                };
                lt.Add(ltr);
                global::DaonCad.Core.AnnotationFont.Register(tr, ltr, true);
            }
        }
    }
}
