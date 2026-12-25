using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;

namespace DaonCad.General.Layer
{
    public enum BlockOnLayer
    {
        [Core.Label("블록 삭제")] Delete,
        [Core.Label("블록 삭제 안 함")] Keep,
        [Core.Label("지정 레이어로 옮김")] Move,
    }

    /// <summary>
    /// 도면 데이터베이스 단위 레이어 작업. 활성 도면이 아닌 도면(여러 도면 일괄 처리)에도 쓰므로
    /// Acad.Db / Acad.Add를 쓰지 않고 넘겨받은 db만 쓴다.
    /// </summary>
    internal static class LayerDb
    {
        public sealed class MoveOptions
        {
            public bool SkipLocked, BlockInner;
            public PropMode Color, Linetype, LineWeight, Transparency;
        }

        public static MoveOptions Options(ChangeLayerSettings s) => new MoveOptions
        {
            SkipLocked = s.SkipLocked, BlockInner = s.BlockInner,
            Color = s.Color, Linetype = s.Linetype, LineWeight = s.LineWeight, Transparency = s.Transparency,
        };

        public static ObjectId Ensure(Transaction tr, Database db, string name, short color = 7)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name)) return lt[name];
            lt.UpgradeOpen();
            var rec = new LayerTableRecord { Name = name, Color = Color.FromColorIndex(ColorMethod.ByAci, color) };
            var id = lt.Add(rec);
            global::DaonCad.Core.AnnotationFont.Register(tr, rec, true);
            return id;
        }

        public static HashSet<string> Locked(Transaction tr, Database db) =>
            new HashSet<string>(LayerAccess.Read(tr, db).Where(l => l.Locked).Select(l => l.Name), StringComparer.OrdinalIgnoreCase);

        /// <summary>객체들을 레이어로 옮긴다 (블록 내부 포함 옵션). 옮긴 개수.</summary>
        public static int MoveToLayer(Transaction tr, Database db, IEnumerable<ObjectId> ids, ObjectId layerId, MoveOptions o)
        {
            var locked = o.SkipLocked ? Locked(tr, db) : null;
            var seen = new HashSet<ObjectId>();
            int n = 0;
            foreach (var id in ids)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (locked != null && locked.Contains(e.Layer)) continue;
                n += Move(tr, id, layerId, o);
                if (o.BlockInner && e is BlockReference br) n += MoveInner(tr, br.BlockTableRecord, layerId, o, seen);
            }
            return n;
        }

        private static int MoveInner(Transaction tr, ObjectId btrId, ObjectId layerId, MoveOptions o, HashSet<ObjectId> seen)
        {
            if (!seen.Add(btrId)) return 0;
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.IsFromExternalReference || btr.IsDependent) return 0;
            int n = 0;
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                n += Move(tr, id, layerId, o);
                if (e is BlockReference br) n += MoveInner(tr, br.BlockTableRecord, layerId, o, seen);
            }
            return n;
        }

        private static int Move(Transaction tr, ObjectId id, ObjectId layerId, MoveOptions o)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
            var old = e.LayerId;
            if (old == layerId && o.Color == PropMode.Keep && o.Linetype == PropMode.Keep && o.LineWeight == PropMode.Keep && o.Transparency == PropMode.Keep) return 0;
            e.LayerId = layerId;
            ApplyProps(tr, e, old, o);
            return 1;
        }

        /// <summary>
        /// 레이어를 바꾼 뒤 특성 처리. 보존 = ByLayer였던 특성을 원래 레이어 값으로 고정해 보이는 모양을 유지.
        /// </summary>
        public static void ApplyProps(Transaction tr, Entity e, ObjectId oldLayer, MoveOptions o)
        {
            LayerTableRecord old = null;
            LayerTableRecord Old() => old ?? (old = (LayerTableRecord)tr.GetObject(oldLayer, OpenMode.ForRead));

            switch (o.Color)
            {
                case PropMode.ByLayer: e.ColorIndex = 256; break;
                case PropMode.ByBlock: e.ColorIndex = 0; break;
                case PropMode.Preserve: if (e.Color.IsByLayer) e.Color = Old().Color; break;
            }
            switch (o.Linetype)
            {
                case PropMode.ByLayer: e.Linetype = "ByLayer"; break;
                case PropMode.ByBlock: e.Linetype = "ByBlock"; break;
                case PropMode.Preserve: if (string.Equals(e.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)) e.LinetypeId = Old().LinetypeObjectId; break;
            }
            switch (o.LineWeight)
            {
                case PropMode.ByLayer: e.LineWeight = LineWeight.ByLayer; break;
                case PropMode.ByBlock: e.LineWeight = LineWeight.ByBlock; break;
                case PropMode.Preserve: if (e.LineWeight == LineWeight.ByLayer) e.LineWeight = Old().LineWeight; break;
            }
            switch (o.Transparency)
            {
                case PropMode.ByLayer: e.Transparency = new Transparency(TransparencyMethod.ByLayer); break;
                case PropMode.ByBlock: e.Transparency = new Transparency(TransparencyMethod.ByBlock); break;
                case PropMode.Preserve: if (e.Transparency.IsByLayer) e.Transparency = Old().Transparency; break;
            }
        }

        /// <summary>같은 공간에 복사해 레이어를 바꾼다. 새 객체 id들.</summary>
        public static List<ObjectId> CopyToLayer(Transaction tr, Database db, IEnumerable<ObjectId> ids, ObjectId layerId, MoveOptions o)
        {
            var locked = o.SkipLocked ? Locked(tr, db) : null;
            var byOwner = new Dictionary<ObjectId, ObjectIdCollection>();
            foreach (var id in ids)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (locked != null && locked.Contains(e.Layer)) continue;
                if (!byOwner.TryGetValue(e.OwnerId, out var c)) byOwner[e.OwnerId] = c = new ObjectIdCollection();
                c.Add(id);
            }
            var res = new List<ObjectId>();
            foreach (var kv in byOwner)
            {
                var map = new IdMapping();
                db.DeepCloneObjects(kv.Value, kv.Key, map, false);
                foreach (IdPair p in map)
                {
                    if (!p.IsPrimary || !p.IsCloned) continue;
                    var c = (Entity)tr.GetObject(p.Value, OpenMode.ForWrite);
                    var old = c.LayerId;
                    c.LayerId = layerId;
                    ApplyProps(tr, c, old, o);
                    res.Add(p.Value);
                }
            }
            return res;
        }

        /// <summary>도면의 모든 블록 정의(모형·배치 공간 포함). 외부참조·종속 블록은 뺀다.</summary>
        public static IEnumerable<BlockTableRecord> Blocks(Transaction tr, Database db, bool layoutsOnly)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;
                if (layoutsOnly && !btr.IsLayout) continue;
                yield return btr;
            }
        }

        /// <summary>
        /// 지정 레이어의 객체를 지운다. 블록 참조는 blockMode대로, 블록 정의 안의 객체는 inner일 때만.
        /// 지운 개수와 옮긴 블록 수.
        /// </summary>
        public static (int erased, int moved) EraseOnLayers(Transaction tr, Database db, ICollection<string> layers, BlockOnLayer blockMode, ObjectId moveTo, bool inner)
        {
            var set = new HashSet<string>(layers, StringComparer.OrdinalIgnoreCase);
            int erased = 0, moved = 0;
            foreach (var btr in Blocks(tr, db, layoutsOnly: !inner).ToList())
            {
                foreach (ObjectId id in btr)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e) || !set.Contains(e.Layer)) continue;
                    if (e is BlockReference && btr.IsLayout)
                    {
                        if (blockMode == BlockOnLayer.Keep) continue;
                        if (blockMode == BlockOnLayer.Move)
                        {
                            var w = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                            w.LayerId = moveTo;
                            moved++;
                            continue;
                        }
                    }
                    if (e is Viewport) continue; // 배치의 뷰포트는 지우지 않는다
                    tr.GetObject(id, OpenMode.ForWrite, false, true).Erase();
                    erased++;
                }
            }
            return (erased, moved);
        }

        /// <summary>여러 레이어의 객체를 대상 레이어로 모두 옮긴다 (블록 정의 안 포함). 옮긴 개수.</summary>
        public static int MergeInto(Transaction tr, Database db, ICollection<string> sources, ObjectId target, MoveOptions o)
        {
            var set = new HashSet<string>(sources, StringComparer.OrdinalIgnoreCase);
            int n = 0;
            foreach (var btr in Blocks(tr, db, false).ToList())
                foreach (ObjectId id in btr)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e) || !set.Contains(e.Layer)) continue;
                    var w = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                    var old = w.LayerId;
                    w.LayerId = target;
                    ApplyProps(tr, w, old, o);
                    n++;
                }
            return n;
        }

        /// <summary>
        /// 쓰이지 않는 레이어를 지운다 (0·Defpoints·현재·외부참조 레이어는 캐드가 지우지 않음). 지운 이름들.
        /// </summary>
        public static List<string> Purge(Transaction tr, Database db, ICollection<string> names)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ids = new ObjectIdCollection();
            foreach (var n in names)
                if (lt.Has(n) && n != "0" && !n.Equals("Defpoints", StringComparison.OrdinalIgnoreCase) && n.IndexOf('|') < 0 && lt[n] != db.Clayer)
                    ids.Add(lt[n]);
            if (ids.Count == 0) return new List<string>();
            db.Purge(ids);
            var res = new List<string>();
            foreach (ObjectId id in ids)
            {
                var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                res.Add(rec.Name);
                rec.Erase();
            }
            return res;
        }

        /// <summary>레이어 이름 바꾸기. 새 이름이 이미 있으면 그 레이어로 병합하고 원래 레이어는 지운다.</summary>
        public static bool Rename(Transaction tr, Database db, string from, string to, out bool merged)
        {
            merged = false;
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(from) || from == "0" || from.IndexOf('|') >= 0 || !LayerNaming.IsValid(to)) return false;
            if (lt.Has(to) && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            {
                MergeInto(tr, db, new[] { from }, lt[to], new MoveOptions());
                if (db.Clayer == lt[from]) db.Clayer = lt[to];
                Purge(tr, db, new[] { from });
                merged = true;
                return true;
            }
            var rec = (LayerTableRecord)tr.GetObject(lt[from], OpenMode.ForWrite);
            rec.Name = to;
            return true;
        }
    }
}
