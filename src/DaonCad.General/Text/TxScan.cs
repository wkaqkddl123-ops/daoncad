using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using DaonCad.Core;

namespace DaonCad.General.Tx
{
    public enum FindScope
    {
        [Label("전체 도면 (모형 + 배치)")] All,
        [Label("현재 공간")] Current,
        [Label("모형")] Model,
        [Label("배치")] Layouts,
        [Label("선택한 객체")] Selection,
    }

    /// <summary>찾을 객체 종류 (설정 공용)</summary>
    public class TxTargets
    {
        [Setting("단일행 문자", "찾을 객체", Column = 1)] public bool Text { get; set; } = true;
        [Setting("여러 줄 문자", "찾을 객체", Column = 1)] public bool MText { get; set; } = true;
        [Setting("블록 속성", "찾을 객체", Column = 1)] public bool Attr { get; set; } = true;
        [Setting("치수 (재지정 값)", "찾을 객체", Column = 1)] public bool Dim { get; set; }
        [Setting("다중 지시선", "찾을 객체", Column = 1)] public bool Leader { get; set; } = true;
        [Setting("블록 안 문자", "찾을 객체", Column = 1)] public bool InBlocks { get; set; }
        [Setting("꺼진·동결 레이어 빼기", "찾을 객체", Column = 1)] public bool SkipOff { get; set; } = true;
        [Setting("잠긴 레이어 빼기", "찾을 객체", Column = 1)] public bool SkipLocked { get; set; }
    }

    /// <summary>문자 하나 (찾은 결과): 객체 id, 놓인 공간 이름, 내용, 블록 참조(속성이면)</summary>
    internal sealed class TxHit
    {
        public ObjectId Id, SpaceId, OwnerRef;
        public string Space, Text;
        public bool InBlockDef;
    }

    /// <summary>도면에서 문자 모으기 (모형·배치·블록 정의·속성·치수·지시선)</summary>
    internal static class TxScan
    {
        public static List<TxHit> Collect(Database db, Transaction tr, FindScope scope, TxTargets t, ICollection<ObjectId> selection = null)
        {
            var res = new List<TxHit>();
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId lid in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                if (l.IsOff || l.IsFrozen) off.Add(l.Name);
                if (l.IsLocked) locked.Add(l.Name);
            }
            bool Skip(Entity e) => (t.SkipOff && off.Contains(e.Layer)) || (t.SkipLocked && locked.Contains(e.Layer));

            var blocks = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var current = db.CurrentSpaceId;
            var doneDefs = new HashSet<ObjectId>();

            void Visit(ObjectId id, BlockTableRecord space, string spaceName)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e) || Skip(e)) return;
                switch (e)
                {
                    case BlockReference br:
                        if (t.Attr)
                            foreach (ObjectId aid in br.AttributeCollection)
                            {
                                if (!((aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)) is AttributeReference ar) || ar.Invisible) continue;
                                res.Add(new TxHit { Id = aid, SpaceId = space.ObjectId, OwnerRef = id, Space = spaceName, Text = ar.IsMTextAttribute ? ar.MTextAttribute.Text : ar.TextString });
                            }
                        if (t.InBlocks) Def(br.BlockTableRecord, spaceName, space.ObjectId);
                        return;
                    case DBText d when t.Text && !(e is AttributeDefinition): Add(e, space, spaceName); return;
                    case MText _ when t.MText: Add(e, space, spaceName); return;
                    case Dimension dim when t.Dim && !string.IsNullOrEmpty(dim.DimensionText) && dim.DimensionText != "<>": Add(e, space, spaceName); return;
                    case MLeader ml when t.Leader && ml.ContentType == ContentType.MTextContent: Add(e, space, spaceName); return;
                }
            }

            void Add(Entity e, BlockTableRecord space, string spaceName)
            {
                var txt = TxCore.Get(e);
                if (e is Dimension dim) txt = dim.DimensionText;
                if (txt != null) res.Add(new TxHit { Id = e.ObjectId, SpaceId = space.ObjectId, Space = spaceName, Text = txt, InBlockDef = !space.IsLayout });
            }

            void Def(ObjectId defId, string where, ObjectId spaceId)
            {
                if (!doneDefs.Add(defId)) return;
                var def = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                if (def.IsFromExternalReference || def.IsDependent || def.IsLayout) return;
                foreach (ObjectId id in def) Visit(id, def, where + " › " + def.Name);
            }

            if (scope == FindScope.Selection)
            {
                if (selection == null) return res;
                foreach (var id in selection)
                {
                    if (id.IsErased) continue;
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var sp = (BlockTableRecord)tr.GetObject(e.OwnerId, OpenMode.ForRead);
                    Visit(id, sp, SpaceName(tr, sp));
                }
                return res;
            }
            foreach (ObjectId sid in blocks)
            {
                var sp = (BlockTableRecord)tr.GetObject(sid, OpenMode.ForRead);
                if (!sp.IsLayout) continue;
                bool model = sid == blocks[BlockTableRecord.ModelSpace];
                if (scope == FindScope.Current && sid != current) continue;
                if (scope == FindScope.Model && !model) continue;
                if (scope == FindScope.Layouts && model) continue;
                var name = SpaceName(tr, sp);
                foreach (ObjectId id in sp) Visit(id, sp, name);
            }
            return res;
        }

        public static string SpaceName(Transaction tr, BlockTableRecord sp)
        {
            if (!sp.IsLayout) return sp.Name;
            try { return ((Layout)tr.GetObject(sp.LayoutId, OpenMode.ForRead)).LayoutName; } catch (Autodesk.AutoCAD.Runtime.Exception) { return sp.Name; }
        }

        /// <summary>찾은 문자 내용 바꾸기 (치수는 재지정 값)</summary>
        public static bool SetText(Transaction tr, ObjectId id, string v)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
            if (e is AttributeReference ar && ar.IsMTextAttribute)
            {
                var mt = ar.MTextAttribute; mt.Contents = TxCore.Escape(v); ar.MTextAttribute = mt; ar.UpdateMTextAttribute(); return true;
            }
            return TxCore.Set(e, v);
        }

        /// <summary>레이어 잠금을 잠시 풀고 work 실행 후 되돌린다</summary>
        public static void Unlocked(Database db, Transaction tr, IEnumerable<ObjectId> ids, Action work)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var layers = ids.Where(i => !i.IsErased).Select(i => ((Entity)tr.GetObject(i, OpenMode.ForRead)).LayerId).Distinct().ToList();
            var unlocked = new List<LayerTableRecord>();
            foreach (var lid in layers)
            {
                var l = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                if (l.IsLocked) { l.UpgradeOpen(); l.IsLocked = false; unlocked.Add(l); }
            }
            try { work(); }
            finally { foreach (var l in unlocked) l.IsLocked = true; }
        }
    }
}
