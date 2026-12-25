using System;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlMissingDrawCommands))]

namespace DaonCad.General.Tools
{
    // 메뉴에는 있었지만 실제 명령이 없던 그리기 도구의 1차 구현이다.
    // 모든 객체는 현재 공간에 표준 AutoCAD Entity로 작성해 별도 런타임 데이터에 의존하지 않는다.
    public sealed class TlMissingDrawCommands
    {
        [CommandMethod("DAONCAD", "DG103", CommandFlags.Modal)]
        public void DrawInsulation() { DrawInsulationCore("단열재 시작점", "단열재 끝점", 5.0); }

        [CommandMethod("DAONCAD", "DG104", CommandFlags.Modal)]
        public void DrawInsulationSimple() { DrawInsulationCore("간편 단열재 시작점", "끝점", 3.0); }

        [CommandMethod("DAONCAD", "DG105", CommandFlags.Modal)]
        public void DrawDrainBoard()
        {
            Point3d a, b;
            if (!GetTwoPoints("배수판 첫 모서리", "반대 모서리", out a, out b)) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ms = ModelSpace(tr);
                AddRectangle(ms, tr, a, b);
                var minX = Math.Min(a.X, b.X); var maxX = Math.Max(a.X, b.X);
                var minY = Math.Min(a.Y, b.Y); var maxY = Math.Max(a.Y, b.Y);
                var spacing = Math.Max(Math.Min(maxX - minX, maxY - minY) / 8.0, 1.0);
                for (double x = minX + spacing * .5; x < maxX; x += spacing)
                    for (double y = minY + spacing * .5; y < maxY; y += spacing)
                        AddEntity(ms, tr, new Circle(new Point3d(x, y, a.Z), Vector3d.ZAxis, spacing * .14));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n배수판 표기를 작성했습니다.");
        }

        [CommandMethod("DAONCAD", "DG106", CommandFlags.Modal)]
        public void DrawDeckPlate()
        {
            Point3d a, b;
            if (!GetTwoPoints("데크플레이트 첫 모서리", "반대 모서리", out a, out b)) return;
            var minX = Math.Min(a.X, b.X); var maxX = Math.Max(a.X, b.X);
            var minY = Math.Min(a.Y, b.Y); var maxY = Math.Max(a.Y, b.Y);
            var pitch = Math.Max((maxX - minX) / 10.0, 1.0);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ms = ModelSpace(tr);
                AddRectangle(ms, tr, a, b);
                var pl = new Polyline(); int i = 0;
                for (double x = minX; x <= maxX + pitch * .01; x += pitch)
                {
                    var y = (i++ % 2 == 0) ? minY + (maxY - minY) * .25 : minY + (maxY - minY) * .75;
                    pl.AddVertexAt(pl.NumberOfVertices, new Point2d(Math.Min(x, maxX), y), 0, 0, 0);
                }
                AddEntity(ms, tr, pl); global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n골 데크플레이트를 작성했습니다.");
        }

        [CommandMethod("DAONCAD", "DG107", CommandFlags.Modal)]
        public void DrawMensurationTable()
        {
            var selected = Acad.Ed.GetEntity("\n면적을 계산할 닫힌 폴리선을 선택: ");
            if (selected.Status != PromptStatus.OK) return;
            var location = Acad.Ed.GetPoint("\n구적표 삽입점: ");
            if (location.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = tr.GetObject(selected.ObjectId, OpenMode.ForRead) as Polyline;
                if (pl == null || !pl.Closed) { Acad.Write("\n닫힌 2D 폴리선만 사용할 수 있습니다."); return; }
                var ms = ModelSpace(tr);
                var area = Math.Abs(pl.Area);
                AddEntity(ms, tr, new DBText { TextString = "구적표", Height = 3.5, Position = location.Value });
                AddEntity(ms, tr, new DBText { TextString = string.Format(CultureInfo.InvariantCulture, "면적 = {0:N2} ㎡", area), Height = 3.0, Position = new Point3d(location.Value.X, location.Value.Y - 5.0, location.Value.Z) });
                AddEntity(ms, tr, new DBText { TextString = string.Format(CultureInfo.InvariantCulture, "둘레 = {0:N2} m", pl.Length), Height = 3.0, Position = new Point3d(location.Value.X, location.Value.Y - 9.0, location.Value.Z) });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        [CommandMethod("DAONCAD", "DG108", CommandFlags.Modal)]
        public void CurveToStraightLine()
        {
            var selected = Acad.Ed.GetEntity("\n전개할 선 또는 폴리선을 선택: ");
            if (selected.Status != PromptStatus.OK) return;
            var start = Acad.Ed.GetPoint("\n전개선 시작점: ");
            if (start.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = tr.GetObject(selected.ObjectId, OpenMode.ForRead) as Curve;
                if (curve == null) { Acad.Write("\n선, 호 또는 폴리선만 선택할 수 있습니다."); return; }
                var length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                var end = new Point3d(start.Value.X + length, start.Value.Y, start.Value.Z);
                var ms = ModelSpace(tr);
                AddEntity(ms, tr, new Line(start.Value, end));
                AddEntity(ms, tr, new DBText { TextString = string.Format(CultureInfo.InvariantCulture, "L={0:N2}", length), Height = 3.0, Position = new Point3d((start.Value.X + end.X) * .5, start.Value.Y + 3.0, start.Value.Z) });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        [CommandMethod("DAONCAD", "DG109", CommandFlags.Modal)]
        public void DrawSteelSection()
        {
            var center = Acad.Ed.GetPoint("\n형강 중심점: ");
            if (center.Status != PromptStatus.OK) return;
            var width = Acad.Ed.GetDouble("\n플랜지 폭 <200>: ");
            var height = Acad.Ed.GetDouble("\n전체 높이 <300>: ");
            var w = width.Status == PromptStatus.OK && width.Value > 0 ? width.Value : 200.0;
            var h = height.Status == PromptStatus.OK && height.Value > 0 ? height.Value : 300.0;
            var tf = Math.Max(h * .08, 8.0); var tw = Math.Max(w * .08, 6.0);
            var x = center.Value.X; var y = center.Value.Y;
            var pts = new[] { new Point2d(x-w/2,y-h/2),new Point2d(x+w/2,y-h/2),new Point2d(x+w/2,y-h/2+tf),new Point2d(x+tw/2,y-h/2+tf),new Point2d(x+tw/2,y+h/2-tf),new Point2d(x+w/2,y+h/2-tf),new Point2d(x+w/2,y+h/2),new Point2d(x-w/2,y+h/2),new Point2d(x-w/2,y+h/2-tf),new Point2d(x-tw/2,y+h/2-tf),new Point2d(x-tw/2,y-h/2+tf),new Point2d(x-w/2,y-h/2+tf) };
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) { var ms = ModelSpace(tr); var pl = new Polyline(); for (var i=0;i<pts.Length;i++) pl.AddVertexAt(i,pts[i],0,0,0); pl.Closed=true; AddEntity(ms,tr,pl); global::DaonCad.Core.AnnotationFont.Commit(tr); }
        }

        [CommandMethod("DAONCAD", "DG110", CommandFlags.Modal)]
        public void DrawWiring()
        {
            Point3d a,b; if(!GetTwoPoints("배선 시작점", "배선 끝점", out a,out b)) return;
            var wires=Acad.Ed.GetInteger("\n가닥 수 <3>: "); var count=wires.Status==PromptStatus.OK&&wires.Value>0?wires.Value:3;
            using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);AddEntity(ms,tr,new Line(a,b));var m=Mid(a,b);AddEntity(ms,tr,new Circle(m,Vector3d.ZAxis,Math.Max(a.DistanceTo(b)*.02,2)));AddEntity(ms,tr,new DBText{TextString=count+"C",Height=3,Position=new Point3d(m.X,m.Y+4,m.Z)});global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG111", CommandFlags.Modal)]
        public void PlaceDetectors()
        {
            Point3d a,b;if(!GetTwoPoints("감지기 영역 첫 모서리","반대 모서리",out a,out b))return;
            var rows=Acad.Ed.GetInteger("\n행 수 <2>: ");var cols=Acad.Ed.GetInteger("\n열 수 <2>: ");var r=rows.Status==PromptStatus.OK&&rows.Value>0?rows.Value:2;var c=cols.Status==PromptStatus.OK&&cols.Value>0?cols.Value:2;
            using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);AddRectangle(ms,tr,a,b);for(var y=0;y<r;y++)for(var x=0;x<c;x++){var p=new Point3d(Math.Min(a.X,b.X)+(Math.Abs(b.X-a.X)*(x+.5)/c),Math.Min(a.Y,b.Y)+(Math.Abs(b.Y-a.Y)*(y+.5)/r),a.Z);AddEntity(ms,tr,new Circle(p,Vector3d.ZAxis,2.5));AddEntity(ms,tr,new Line(new Point3d(p.X-3,p.Y,p.Z),new Point3d(p.X+3,p.Y,p.Z)));AddEntity(ms,tr,new Line(new Point3d(p.X,p.Y-3,p.Z),new Point3d(p.X,p.Y+3,p.Z)));}global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG112", CommandFlags.Modal)]
        public void DrawFilletLine()
        {
            Point3d a,b;if(!GetTwoPoints("첫 점","대각점",out a,out b))return;var corner=new Point3d(a.X,b.Y,a.Z);
            using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);var pl=new Polyline();pl.AddVertexAt(0,new Point2d(a.X,a.Y),0,0,0);pl.AddVertexAt(1,new Point2d(corner.X,corner.Y),.414213562,0,0);pl.AddVertexAt(2,new Point2d(b.X,b.Y),0,0,0);AddEntity(ms,tr,pl);global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG113", CommandFlags.Modal)]
        public void DrawBoxOpening()
        {
            Point3d a,b;if(!GetTwoPoints("오프닝 첫 모서리","반대 모서리",out a,out b))return;
            using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);AddRectangle(ms,tr,a,b);AddEntity(ms,tr,new Line(a,b));AddEntity(ms,tr,new Line(new Point3d(a.X,b.Y,a.Z),new Point3d(b.X,a.Y,a.Z)));var m=Mid(a,b);AddEntity(ms,tr,new DBText{TextString="OPENING",Height=3,Position=new Point3d(m.X,m.Y+4,m.Z)});global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG114", CommandFlags.Modal)]
        public void DrawEasyRectangle()
        {
            Point3d a,b;if(!GetTwoPoints("사각형 첫 모서리","반대 모서리",out a,out b))return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){AddRectangle(ModelSpace(tr),tr,a,b);global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG115", CommandFlags.Modal)]
        public void DrawDetail()
        {
            var selection=Acad.Ed.GetSelection();if(selection.Status!=PromptStatus.OK||selection.Value.Count==0)return;
            var insert=Acad.Ed.GetPoint("\n상세도 삽입 기준점: ");if(insert.Status!=PromptStatus.OK)return;
            var scalePrompt=Acad.Ed.GetDouble("\n상세 확대 배율 <2>: ");var scale=scalePrompt.Status==PromptStatus.OK&&scalePrompt.Value>0?scalePrompt.Value:2.0;
            using(var tr=Acad.Db.TransactionManager.StartTransaction())
            {
                var min=new Point3d(double.MaxValue,double.MaxValue,double.MaxValue);var max=new Point3d(double.MinValue,double.MinValue,double.MinValue);
                foreach(SelectedObject so in selection.Value){if(so==null)continue;var entity=tr.GetObject(so.ObjectId,OpenMode.ForRead) as Entity;if(entity==null)continue;try{var ext=entity.GeometricExtents;min=new Point3d(Math.Min(min.X,ext.MinPoint.X),Math.Min(min.Y,ext.MinPoint.Y),Math.Min(min.Z,ext.MinPoint.Z));max=new Point3d(Math.Max(max.X,ext.MaxPoint.X),Math.Max(max.Y,ext.MaxPoint.Y),Math.Max(max.Z,ext.MaxPoint.Z));}catch{}}
                if(min.X==double.MaxValue){Acad.Write("\n상세도를 만들 수 있는 객체가 없습니다.");return;}
                var ms=ModelSpace(tr);var transform=Matrix3d.Scaling(scale,min)*Matrix3d.Displacement(insert.Value-min);
                foreach(SelectedObject so in selection.Value){if(so==null)continue;var entity=tr.GetObject(so.ObjectId,OpenMode.ForRead) as Entity;if(entity==null)continue;var copy=entity.Clone() as Entity;if(copy==null)continue;copy.TransformBy(transform);AddEntity(ms,tr,copy);}
                var size=max-min;var far=new Point3d(insert.Value.X+size.X*scale,insert.Value.Y+size.Y*scale,insert.Value.Z);AddRectangle(ms,tr,insert.Value,far);AddEntity(ms,tr,new DBText{TextString="DETAIL x"+scale.ToString("0.##",CultureInfo.InvariantCulture),Height=3.0,Position=new Point3d(insert.Value.X,far.Y+4,insert.Value.Z)});global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        [CommandMethod("DAONCAD", "DG116", CommandFlags.Modal)]
        public void DrawThreePointRectangle()
        {
            var p1=Acad.Ed.GetPoint("\n첫 점: ");if(p1.Status!=PromptStatus.OK)return;var p2=Acad.Ed.GetPoint(new PromptPointOptions("\n두번째 점 (폭 방향): "){BasePoint=p1.Value,UseBasePoint=true});if(p2.Status!=PromptStatus.OK)return;var p3=Acad.Ed.GetPoint(new PromptPointOptions("\n세번째 점 (높이 방향): "){BasePoint=p1.Value,UseBasePoint=true});if(p3.Status!=PromptStatus.OK)return;
            var p4=new Point3d(p2.Value.X+p3.Value.X-p1.Value.X,p2.Value.Y+p3.Value.Y-p1.Value.Y,p1.Value.Z);using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);var pl=new Polyline();var ps=new[]{p1.Value,p2.Value,p4,p3.Value};for(var i=0;i<4;i++)pl.AddVertexAt(i,new Point2d(ps[i].X,ps[i].Y),0,0,0);pl.Closed=true;AddEntity(ms,tr,pl);global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG117", CommandFlags.Modal)]
        public void DrawCenterLine()
        {
            var entity=Acad.Ed.GetEntity("\n원, 호 또는 선을 선택: ");if(entity.Status!=PromptStatus.OK)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var e=tr.GetObject(entity.ObjectId,OpenMode.ForRead) as Entity;var ms=ModelSpace(tr);if(e is Circle){var c=(Circle)e;var ext=c.Radius*1.25;AddEntity(ms,tr,new Line(new Point3d(c.Center.X-ext,c.Center.Y,c.Center.Z),new Point3d(c.Center.X+ext,c.Center.Y,c.Center.Z)));AddEntity(ms,tr,new Line(new Point3d(c.Center.X,c.Center.Y-ext,c.Center.Z),new Point3d(c.Center.X,c.Center.Y+ext,c.Center.Z)));}else if(e is Curve){var c=(Curve)e;AddEntity(ms,tr,new Line(c.StartPoint,c.EndPoint));}else{Acad.Write("\n지원하지 않는 객체입니다.");return;}global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG118", CommandFlags.Modal)]
        public void DrawPolylineCenter()
        {
            var a=Acad.Ed.GetEntity("\n첫 번째 선 또는 폴리선 선택: ");if(a.Status!=PromptStatus.OK)return;var b=Acad.Ed.GetEntity("\n두 번째 선 또는 폴리선 선택: ");if(b.Status!=PromptStatus.OK)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var c1=tr.GetObject(a.ObjectId,OpenMode.ForRead) as Curve;var c2=tr.GetObject(b.ObjectId,OpenMode.ForRead) as Curve;if(c1==null||c2==null){Acad.Write("\n두 개의 선형 객체가 필요합니다.");return;}var ms=ModelSpace(tr);AddEntity(ms,tr,new Line(Mid(c1.StartPoint,c2.StartPoint),Mid(c1.EndPoint,c2.EndPoint)));global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG119", CommandFlags.Modal)]
        public void DrawArrow()
        {
            Point3d a,b;if(!GetTwoPoints("화살표 시작점","화살촉 끝점",out a,out b))return;var len=a.DistanceTo(b);if(len<1e-6)return;var ux=(b.X-a.X)/len;var uy=(b.Y-a.Y)/len;var size=Math.Max(len*.08,2);var left=new Point3d(b.X-ux*size-uy*size*.55,b.Y-uy*size+ux*size*.55,b.Z);var right=new Point3d(b.X-ux*size+uy*size*.55,b.Y-uy*size-ux*size*.55,b.Z);using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);AddEntity(ms,tr,new Line(a,b));AddEntity(ms,tr,new Line(b,left));AddEntity(ms,tr,new Line(b,right));global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG120", CommandFlags.Modal)]
        public void DrawCircleTangents()
        {
            var a=Acad.Ed.GetEntity("\n첫 번째 원 선택: ");if(a.Status!=PromptStatus.OK)return;var b=Acad.Ed.GetEntity("\n두 번째 원 선택: ");if(b.Status!=PromptStatus.OK)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var c1=tr.GetObject(a.ObjectId,OpenMode.ForRead) as Circle;var c2=tr.GetObject(b.ObjectId,OpenMode.ForRead) as Circle;if(c1==null||c2==null){Acad.Write("\n두 개의 원을 선택해야 합니다.");return;}var v=c2.Center-c1.Center;var l=v.Length;if(l<1e-6)return;var n=new Vector3d(-v.Y/l,v.X/l,0);var ms=ModelSpace(tr);foreach(var s in new[]{-1.0,1.0})AddEntity(ms,tr,new Line(c1.Center+n*c1.Radius*s,c2.Center+n*c2.Radius*s));global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG121", CommandFlags.Modal)]
        public void DrawXLine()
        {
            Point3d a,b;if(!GetTwoPoints("XLine 기준점","방향점",out a,out b))return;var d=b-a;if(d.Length<1e-6)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){AddEntity(ModelSpace(tr),tr,new Xline{BasePoint=Mid(a,b),UnitDir=d.GetNormal()});global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG122", CommandFlags.Modal)]
        public void DrawJumpMark()
        {
            Point3d a,b;if(!GetTwoPoints("점프선 시작점","끝점",out a,out b))return;var d=b-a;if(d.Length<1e-6)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var pl=new Polyline();pl.AddVertexAt(0,new Point2d(a.X,a.Y),0,0,0);pl.AddVertexAt(1,new Point2d(b.X,b.Y),0.8,0,0);AddEntity(ModelSpace(tr),tr,pl);global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG124", CommandFlags.Modal)]
        public void DrawSlotHole()
        {
            Point3d a,b;if(!GetTwoPoints("장공 중심선 시작점","끝점",out a,out b))return;var w=Acad.Ed.GetDouble("\n장공 폭 <20>: ");var r=(w.Status==PromptStatus.OK&&w.Value>0?w.Value:20)/2;var d=b-a;if(d.Length<1e-6)return;var n=new Vector3d(-d.Y/d.Length,d.X/d.Length,0);using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);AddEntity(ms,tr,new Circle(a,Vector3d.ZAxis,r));AddEntity(ms,tr,new Circle(b,Vector3d.ZAxis,r));AddEntity(ms,tr,new Line(a+n*r,b+n*r));AddEntity(ms,tr,new Line(a-n*r,b-n*r));global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG125", CommandFlags.Modal)]
        public void DrawWaveLine() { DrawSelectedPattern("물결로 바꿀 선 또는 폴리선 선택", true); }
        [CommandMethod("DAONCAD", "DG126", CommandFlags.Modal)]
        public void DrawZigzagLine() { DrawSelectedPattern("지그재그로 바꿀 선 또는 폴리선 선택", false); }
        [CommandMethod("DAONCAD", "DG123", CommandFlags.Modal)]
        public void DrawFlexibleLine() { DrawSelectedPattern("플렉시블로 바꿀 선 또는 폴리선 선택", true); }

        [CommandMethod("DAONCAD", "DG127", CommandFlags.Modal)]
        public void DrawPerpendicular()
        {
            var selected=Acad.Ed.GetEntity("\n기준 선 또는 폴리선 선택: ");if(selected.Status!=PromptStatus.OK)return;var point=Acad.Ed.GetPoint("\n수직선을 그릴 점: ");if(point.Status!=PromptStatus.OK)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var curve=tr.GetObject(selected.ObjectId,OpenMode.ForRead) as Curve;if(curve==null){Acad.Write("\n선형 객체가 아닙니다.");return;}var foot=curve.GetClosestPointTo(point.Value,false);AddEntity(ModelSpace(tr),tr,new Line(point.Value,foot));global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        [CommandMethod("DAONCAD", "DG128", CommandFlags.Modal)]
        public void DrawLinesFromOnePoint()
        {
            var origin=Acad.Ed.GetPoint("\n공통 시작점: ");if(origin.Status!=PromptStatus.OK)return;using(var tr=Acad.Db.TransactionManager.StartTransaction()){var ms=ModelSpace(tr);while(true){var target=Acad.Ed.GetPoint(new PromptPointOptions("\n끝점 선택 (Enter 종료): "){BasePoint=origin.Value,UseBasePoint=true});if(target.Status!=PromptStatus.OK)break;AddEntity(ms,tr,new Line(origin.Value,target.Value));}global::DaonCad.Core.AnnotationFont.Commit(tr);}
        }

        private static Point3d Mid(Point3d a, Point3d b) { return new Point3d((a.X+b.X)*.5,(a.Y+b.Y)*.5,(a.Z+b.Z)*.5); }

        private static void DrawSelectedPattern(string prompt, bool wave)
        {
            var selected=Acad.Ed.GetEntity("\n"+prompt+": ");if(selected.Status!=PromptStatus.OK)return;
            using(var tr=Acad.Db.TransactionManager.StartTransaction())
            {
                var curve=tr.GetObject(selected.ObjectId,OpenMode.ForRead) as Curve;if(curve==null){Acad.Write("\n선형 객체가 아닙니다.");return;}
                var a=curve.StartPoint;var b=curve.EndPoint;var len=a.DistanceTo(b);if(len<1e-6)return;var n=Math.Max(3,(int)(len/10));var dx=(b.X-a.X)/len;var dy=(b.Y-a.Y)/len;var px=-dy;var py=dx;var amp=Math.Max(len/(n*5.0),1.0);var pl=new Polyline();
                for(var i=0;i<=n*2;i++){var t=(double)i/(n*2);var offset=wave?Math.Sin(t*Math.PI*n)*amp:((i%2==0)?-amp:amp);if(i==0||i==n*2)offset=0;pl.AddVertexAt(i,new Point2d(a.X+(b.X-a.X)*t+px*offset,a.Y+(b.Y-a.Y)*t+py*offset),0,0,0);}AddEntity(ModelSpace(tr),tr,pl);global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private static void DrawInsulationCore(string firstPrompt, string secondPrompt, double amplitude)
        {
            Point3d a, b;
            if (!GetTwoPoints(firstPrompt, secondPrompt, out a, out b)) return;
            var length = a.DistanceTo(b); if (length < 1e-6) return;
            var count = Math.Max(2, (int)(length / (amplitude * 2.0)));
            var dx = (b.X-a.X)/length; var dy=(b.Y-a.Y)/length; var nx=-dy; var ny=dx;
            using (var tr=Acad.Db.TransactionManager.StartTransaction()) { var ms=ModelSpace(tr); var pl=new Polyline(); pl.AddVertexAt(0,new Point2d(a.X,a.Y),0,0,0); for(var i=1;i<count;i++){var t=(double)i/count;var sign=i%2==0?-1.0:1.0;pl.AddVertexAt(i,new Point2d(a.X+(b.X-a.X)*t+nx*amplitude*sign,a.Y+(b.Y-a.Y)*t+ny*amplitude*sign),0,0,0);}pl.AddVertexAt(pl.NumberOfVertices,new Point2d(b.X,b.Y),0,0,0);AddEntity(ms,tr,pl);global::DaonCad.Core.AnnotationFont.Commit(tr); }
        }

        private static bool GetTwoPoints(string first, string second, out Point3d a, out Point3d b)
        {
            a = Point3d.Origin; b = Point3d.Origin;
            var one = Acad.Ed.GetPoint("\n" + first + ": "); if (one.Status != PromptStatus.OK) return false;
            var two = Acad.Ed.GetPoint(new PromptPointOptions("\n" + second + ": ") { BasePoint = one.Value, UseBasePoint = true }); if (two.Status != PromptStatus.OK) return false;
            a=one.Value;b=two.Value;return true;
        }

        private static BlockTableRecord ModelSpace(Transaction tr)
        {
            var bt=(BlockTable)tr.GetObject(Acad.Db.BlockTableId,OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForWrite);
        }
        private static void AddEntity(BlockTableRecord ms, Transaction tr, Entity entity) { ms.AppendEntity(entity); global::DaonCad.Core.AnnotationFont.Register(tr, entity,true); }
        private static void AddRectangle(BlockTableRecord ms, Transaction tr, Point3d a, Point3d b) { var pl=new Polyline();pl.AddVertexAt(0,new Point2d(a.X,a.Y),0,0,0);pl.AddVertexAt(1,new Point2d(b.X,a.Y),0,0,0);pl.AddVertexAt(2,new Point2d(b.X,b.Y),0,0,0);pl.AddVertexAt(3,new Point2d(a.X,b.Y),0,0,0);pl.Closed=true;AddEntity(ms,tr,pl); }
    }
}
