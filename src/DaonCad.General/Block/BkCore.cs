using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.General.Bk
{
    /// <summary>
    /// 치수·블록 › 블록 42개 명령 공용 AutoCAD 데이터베이스·편집기 도우미
    /// </summary>
    internal static class BkCore
    {
        public static readonly SelectionFilter BlocksFilter =
            new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });

        /// <summary>블록 참조 선택 (미리 선택된 객체 우선, 키워드 S = 설정 변경)</summary>
        public static string PickBlocks(
            string prompt,
            out ObjectId[] ids,
            bool allowImplied = true,
            SelectionFilter filter = null,
            params (string key, string text)[] extraKeywords)
        {
            if (allowImplied)
            {
                var im = Acad.Ed.SelectImplied();
                if (im.Status == PromptStatus.OK)
                {
                    ids = im.Value.GetObjectIds();
                    return null;
                }
            }
            var kws = (extraKeywords ?? Array.Empty<(string, string)>())
                .Concat(new[] { ("S", "설정 변경(S)") })
                .ToArray();
            return Layer.LayerChangeCommands.SelectWithKeywords(prompt, kws, filter ?? BlocksFilter, out ids);
        }

        /// <summary>대화형 AutoCAD에서 명령 시작 시 설정창을 먼저 표시한다 (취소 시 false)</summary>
        public static bool PromptSettingsIfInteractive<T>(string code, string title, string desc) where T : new() =>
            Acad.IsConsole || SettingsDialog.Show(code, title, desc, SettingsStore.Load<T>(code), new[] { new DialogAction("ok", "실행") }) != null;

        /// <summary>설정창 연동 블록 다중 선택 루프</summary>
        public static ObjectId[] SelectBlocksWithSettings<T>(
            string prompt,
            string storeCode,
            string title,
            string desc,
            SelectionFilter filter = null,
            params (string key, string text)[] extraKeywords) where T : new()
        {
            if (!PromptSettingsIfInteractive<T>(storeCode, title, desc))
                return null;
            while (true)
            {
                var kw = PickBlocks(prompt, out var ids, true, filter, extraKeywords);
                if (kw == "S")
                {
                    ShowSettings<T>(storeCode, title, desc);
                    continue;
                }
                return ids;
            }
        }

        public static void ShowSettings<T>(string code, string title, string desc) where T : new() =>
            SettingsDialog.Show(code, title, desc, SettingsStore.Load<T>(code), new[] { new DialogAction("ok", "확인") });

        /// <summary>단일 블록 참조 선택 (키워드 지원)</summary>
        public static ObjectId PickSingleBlock(string prompt, out Point3d pickedWcs, out string keyword, params (string key, string text)[] keywords)
        {
            pickedWcs = Point3d.Origin;
            keyword = null;
            var o = new PromptEntityOptions("\n" + prompt + ": ") { AllowNone = true, AppendKeywordsToMessage = true };
            if (keywords != null)
            {
                foreach (var (k, t) in keywords)
                    o.Keywords.Add(k, k, t);
            }
            o.SetRejectMessage("\n블록 참조(INSERT)를 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword)
            {
                keyword = r.StringResult?.ToUpperInvariant();
                return ObjectId.Null;
            }
            if (r.Status != PromptStatus.OK) return ObjectId.Null;
            pickedWcs = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            return r.ObjectId;
        }

        /// <summary>동적 블록일 때도 원래 정의 이름을 돌려준다</summary>
        public static string EffectiveName(Transaction tr, BlockReference br)
        {
            if (br == null) return "";
            try
            {
                var btrId = EffectiveBtrId(br);
                if (!btrId.IsNull)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    return btr.Name ?? "";
                }
            }
            catch (System.Exception) { }
            return br.Name ?? "";
        }

        public static ObjectId EffectiveBtrId(BlockReference br) =>
            br.IsDynamicBlock && !br.DynamicBlockTableRecord.IsNull ? br.DynamicBlockTableRecord : br.BlockTableRecord;

        /// <summary>도면 내 사용자 블록 정의 이름 목록</summary>
        public static List<string> GetBlockNames(Transaction tr, Database db, bool includeAnonymous = false, bool includeXref = false)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var list = new List<string>();
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.IsLayout) continue;
                if (!includeXref && (btr.IsFromExternalReference || btr.IsDependent)) continue;
                if (!includeAnonymous && (btr.IsAnonymous || btr.Name.StartsWith("*", StringComparison.Ordinal))) continue;
                list.Add(btr.Name);
            }
            list.Sort(Layer.LayerNaming.NaturalComparer.Instance);
            return list;
        }

        /// <summary>도면의 모든 배치(모형+배치) 공간에서 조건에 맞는 블록 참조들을 찾는다</summary>
        public static List<BlockReference> FindBlockRefs(
            Transaction tr,
            Database db,
            Func<BlockReference, string, bool> predicate,
            bool currentSpaceOnly = false,
            bool skipLockedLayers = false)
        {
            var locked = skipLockedLayers ? Layer.LayerDb.Locked(tr, db) : null;
            var res = new List<BlockReference>();
            if (currentSpaceOnly)
            {
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                CollectRefsInSpace(tr, space, predicate, locked, res);
            }
            else
            {
                foreach (var space in Layer.LayerDb.Blocks(tr, db, layoutsOnly: true))
                    CollectRefsInSpace(tr, space, predicate, locked, res);
            }
            return res;
        }

        private static void CollectRefsInSpace(
            Transaction tr,
            BlockTableRecord space,
            Func<BlockReference, string, bool> predicate,
            HashSet<string> locked,
            List<BlockReference> output)
        {
            foreach (ObjectId id in space)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                if (locked != null && locked.Contains(br.Layer)) continue;
                var name = EffectiveName(tr, br);
                if (predicate == null || predicate(br, name))
                    output.Add(br);
            }
        }

        /// <summary>블록 정의를 새 이름으로 복제(DeepClone)한다</summary>
        public static ObjectId CloneDefinition(
            Transaction tr,
            Database db,
            ObjectId srcBtrId,
            string newName,
            bool preserveByLayerProps = false,
            bool renameNestedBlocks = false)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var existing = GetBlockNames(tr, db, includeAnonymous: true, includeXref: true);
            var cleanName = BkMath.IsValidName(newName) ? newName : BkMath.NextUniqueName(newName, existing, paren: true);
            if (bt.Has(cleanName))
                cleanName = BkMath.NextUniqueName(cleanName, existing, paren: true);

            var srcBtr = (BlockTableRecord)tr.GetObject(srcBtrId, OpenMode.ForRead);
            bt.UpgradeOpen();
            var dstBtr = new BlockTableRecord
            {
                Name = cleanName,
                Origin = srcBtr.Origin,
                Units = srcBtr.Units,
                Explodable = srcBtr.Explodable,
                BlockScaling = srcBtr.BlockScaling,
            };
            var dstBtrId = bt.Add(dstBtr);
            global::DaonCad.Core.AnnotationFont.Register(tr, dstBtr, true);

            var entIds = new ObjectIdCollection();
            foreach (ObjectId id in srcBtr)
                entIds.Add(id);

            if (entIds.Count > 0)
            {
                var map = new IdMapping();
                db.DeepCloneObjects(entIds, dstBtrId, map, false);
                foreach (IdPair p in map)
                {
                    if (!p.IsPrimary || !p.IsCloned) continue;
                    if (!(tr.GetObject(p.Value, OpenMode.ForWrite) is Entity ent)) continue;
                    if (preserveByLayerProps)
                        PreserveEntityVisualProps(tr, ent);
                    if (renameNestedBlocks && ent is BlockReference nestedBr)
                    {
                        var nestedBtr = (BlockTableRecord)tr.GetObject(nestedBr.BlockTableRecord, OpenMode.ForRead);
                        if (!nestedBtr.IsFromExternalReference && !nestedBtr.IsDependent && !nestedBtr.IsLayout)
                        {
                            var subName = BkMath.NextUniqueName(cleanName, GetBlockNames(tr, db, true, true), paren: true);
                            var newSubId = CloneDefinition(tr, db, nestedBr.BlockTableRecord, subName, preserveByLayerProps, false);
                            nestedBr.BlockTableRecord = newSubId;
                        }
                    }
                }
            }
            return dstBtrId;
        }

        /// <summary>ByLayer인 객체의 현재 레이어 색상·선종류·선가중치를 객체 자체에 고정하여 레이어가 바뀌어도 모양 유지</summary>
        public static void PreserveEntityVisualProps(Transaction tr, Entity ent)
        {
            if (ent == null || ent.LayerId.IsNull) return;
            var ltr = (LayerTableRecord)tr.GetObject(ent.LayerId, OpenMode.ForRead);
            if (!ent.IsWriteEnabled) ent.UpgradeOpen();
            if (ent.Color.IsByLayer) ent.Color = ltr.Color;
            if (string.Equals(ent.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase) && !ltr.LinetypeObjectId.IsNull)
                ent.LinetypeId = ltr.LinetypeObjectId;
            if (ent.LineWeight == LineWeight.ByLayer)
                ent.LineWeight = ltr.LineWeight;
        }

        /// <summary>블록 참조의 기존 속성값(Tag → Value) 사전을 읽는다</summary>
        public static Dictionary<string, string> ReadAttributes(Transaction tr, BlockReference br)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (br == null || br.AttributeCollection == null) return dict;
            foreach (ObjectId attId in br.AttributeCollection)
            {
                if (attId.IsErased) continue;
                if (tr.GetObject(attId, OpenMode.ForRead) is AttributeReference ar && !string.IsNullOrEmpty(ar.Tag))
                    dict[ar.Tag] = ar.TextString ?? "";
            }
            return dict;
        }

        /// <summary>블록 정의의 AttributeDefinition에 맞춰 블록 참조의 속성을 동기화하고 기존 태그 값을 보존한다</summary>
        public static void SyncAttributes(Transaction tr, BlockReference br, BlockTableRecord btr, Dictionary<string, string> savedValues = null)
        {
            if (br == null || btr == null) return;
            var values = savedValues ?? ReadAttributes(tr, br);
            if (!br.IsWriteEnabled) br.UpgradeOpen();

            var existingIds = new List<ObjectId>();
            foreach (ObjectId attId in br.AttributeCollection)
                existingIds.Add(attId);
            foreach (var attId in existingIds)
            {
                var ar = tr.GetObject(attId, OpenMode.ForWrite) as AttributeReference;
                ar?.Erase();
            }

            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition ad) || ad.Constant) continue;
                var ar = new AttributeReference();
                ar.SetDatabaseDefaults(btr.Database);
                ar.SetAttributeFromBlock(ad, br.BlockTransform);
                if (values.TryGetValue(ad.Tag ?? "", out var val))
                    ar.TextString = val;
                else
                    ar.TextString = ad.TextString ?? "";
                br.AttributeCollection.AppendAttribute(ar);
                global::DaonCad.Core.AnnotationFont.Register(tr, ar, true);
                ar.AdjustAlignment(btr.Database);
            }
        }

        /// <summary>지정한 공간에 블록 참조를 삽입하고 속성 정의도 함께 생성한다</summary>
        public static BlockReference InsertBlockRef(
            Transaction tr,
            Database db,
            ObjectId spaceId,
            ObjectId btrId,
            Point3d position,
            Scale3d scale,
            double rotation,
            string layer = null,
            Color color = null,
            Dictionary<string, string> attrValues = null)
        {
            var br = new BlockReference(position, btrId)
            {
                ScaleFactors = scale,
                Rotation = rotation,
            };
            br.SetDatabaseDefaults(db);
            if (!string.IsNullOrWhiteSpace(layer))
            {
                Layer.LayerDb.Ensure(tr, db, layer.Trim(), 7);
                br.Layer = layer.Trim();
            }
            if (color != null) br.Color = color;

            var space = (BlockTableRecord)tr.GetObject(spaceId, OpenMode.ForWrite);
            space.AppendEntity(br);
            global::DaonCad.Core.AnnotationFont.Register(tr, br, true);

            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.HasAttributeDefinitions)
                SyncAttributes(tr, br, btr, attrValues);

            return br;
        }

        /// <summary>
        /// 블록 참조를 폭파하여 소유 공간에 추가한다.
        /// 속성값을 일반 문자로 유지(keepAttrAsText)하고, 레이어·색상 상속/변경을 처리한다.
        /// </summary>
        public static List<ObjectId> ExplodeBlockRef(
            Transaction tr,
            Database db,
            BlockReference br,
            bool keepAttrAsText = true,
            string targetLayer = null,
            Color overrideColor = null,
            bool preserveInnerColor = false,
            bool eraseOriginal = true)
        {
            var created = new List<ObjectId>();
            if (br == null || br.IsErased) return created;

            var space = (BlockTableRecord)tr.GetObject(br.OwnerId, OpenMode.ForWrite);
            if (!string.IsNullOrWhiteSpace(targetLayer))
                Layer.LayerDb.Ensure(tr, db, targetLayer.Trim(), 7);

            // 1) 속성 참조를 문자로 변환
            if (keepAttrAsText && br.AttributeCollection != null)
            {
                foreach (ObjectId attId in br.AttributeCollection)
                {
                    if (!(tr.GetObject(attId, OpenMode.ForRead) is AttributeReference ar) || ar.Invisible) continue;
                    var dt = new DBText
                    {
                        TextString = ar.TextString ?? "",
                        Height = ar.Height > 0 ? ar.Height : 2.5,
                        Rotation = ar.Rotation,
                        WidthFactor = ar.WidthFactor > 0 ? ar.WidthFactor : 1.0,
                        Oblique = ar.Oblique,
                        TextStyleId = ar.TextStyleId,
                        HorizontalMode = ar.HorizontalMode,
                        VerticalMode = ar.VerticalMode,
                        Position = ar.Position,
                        Layer = ar.Layer == "0" ? br.Layer : ar.Layer,
                        Color = ar.Color.IsByBlock ? br.Color : ar.Color,
                    };
                    if (dt.HorizontalMode != TextHorizontalMode.TextLeft || dt.VerticalMode != TextVerticalMode.TextBase)
                        dt.AlignmentPoint = ar.AlignmentPoint;

                    ApplyExplodedEntityStyle(tr, db, dt, br, targetLayer, overrideColor, preserveInnerColor);
                    var tid = space.AppendEntity(dt);
                    global::DaonCad.Core.AnnotationFont.Register(tr, dt, true);
                    dt.AdjustAlignment(db);
                    created.Add(tid);
                }
            }

            // 2) 블록 내부 객체 폭파
            using (var objs = new DBObjectCollection())
            {
                try
                {
                    br.Explode(objs);
                }
                catch (System.Exception)
                {
                    // Explode 실패 시 블록 정의 객체들을 직접 변환 복제
                    var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                    foreach (ObjectId eid in btr)
                    {
                        if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity srcEnt)) continue;
                        var clone = (Entity)srcEnt.Clone();
                        clone.TransformBy(br.BlockTransform);
                        objs.Add(clone);
                    }
                }

                foreach (DBObject obj in objs)
                {
                    if (!(obj is Entity ent))
                    {
                        obj.Dispose();
                        continue;
                    }
                    if (ent is AttributeDefinition)
                    {
                        if (keepAttrAsText)
                        {
                            ent.Dispose();
                            continue;
                        }
                    }

                    ApplyExplodedEntityStyle(tr, db, ent, br, targetLayer, overrideColor, preserveInnerColor);
                    var id = space.AppendEntity(ent);
                    global::DaonCad.Core.AnnotationFont.Register(tr, ent, true);
                    created.Add(id);
                }
            }

            if (eraseOriginal)
            {
                if (!br.IsWriteEnabled) br.UpgradeOpen();
                br.Erase();
            }
            return created;
        }

        private static void ApplyExplodedEntityStyle(
            Transaction tr,
            Database db,
            Entity ent,
            BlockReference parentBr,
            string targetLayer,
            Color overrideColor,
            bool preserveInnerColor)
        {
            if (ent.Layer == "0" && parentBr != null)
                ent.Layer = parentBr.Layer;
            if (ent.Color.IsByBlock && parentBr != null)
                ent.Color = parentBr.Color;

            if (preserveInnerColor && ent.Color.IsByLayer)
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (lt.Has(ent.Layer))
                {
                    var ltr = (LayerTableRecord)tr.GetObject(lt[ent.Layer], OpenMode.ForRead);
                    ent.Color = ltr.Color;
                }
            }

            if (!string.IsNullOrWhiteSpace(targetLayer))
                ent.Layer = targetLayer.Trim();
            if (overrideColor != null)
                ent.Color = overrideColor;
        }

        /// <summary>중첩 블록까지 재귀적으로 모두 폭파 (BKXNEST)</summary>
        public static int ExplodeNested(
            Transaction tr,
            Database db,
            BlockReference rootBr,
            bool explodeRoot = true,
            string targetLayer = null,
            Color overrideColor = null,
            int maxDepth = 12)
        {
            if (rootBr == null || rootBr.IsErased) return 0;
            if (!explodeRoot)
            {
                // 루트 블록은 유지하고 블록 정의 내부의 하위 블록들만 폭파
                return ExplodeBlocksInsideDefinition(tr, db, rootBr.BlockTableRecord, maxDepth);
            }

            int count = 0;
            var queue = new Queue<(BlockReference br, int depth)>();
            queue.Enqueue((rootBr, 0));

            while (queue.Count > 0)
            {
                var (curr, depth) = queue.Dequeue();
                if (curr == null || curr.IsErased || depth > maxDepth) continue;
                var btr = (BlockTableRecord)tr.GetObject(curr.BlockTableRecord, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;

                var created = ExplodeBlockRef(tr, db, curr, true, targetLayer, overrideColor, false, true);
                count++;
                foreach (var cid in created)
                {
                    if (tr.GetObject(cid, OpenMode.ForRead) is BlockReference childBr)
                        queue.Enqueue((childBr, depth + 1));
                }
            }
            return count;
        }

        private static int ExplodeBlocksInsideDefinition(Transaction tr, Database db, ObjectId btrId, int maxDepth)
        {
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.IsFromExternalReference || btr.IsDependent || btr.IsLayout) return 0;

            int total = 0;
            for (int depth = 0; depth < maxDepth; depth++)
            {
                var nestedRefs = new List<BlockReference>();
                foreach (ObjectId id in btr)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                        nestedRefs.Add(br);
                }
                if (nestedRefs.Count == 0) break;
                foreach (var br in nestedRefs)
                {
                    ExplodeBlockRef(tr, db, br, true, null, null, false, true);
                    total++;
                }
            }
            return total;
        }

        /// <summary>블록 기준점을 변경하고 도면 내 모든 참조의 삽입점을 보정하여 화면 위치를 그대로 유지 (BKBASE)</summary>
        public static int ChangeBasePoint(Transaction tr, Database db, ObjectId btrId, Vector3d localDelta)
        {
            if (localDelta.Length < 1e-9) return 0;
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForWrite);
            if (btr.IsFromExternalReference || btr.IsDependent || btr.IsLayout) return 0;

            var shiftInternal = Matrix3d.Displacement(-localDelta);
            foreach (ObjectId id in btr)
            {
                if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent)
                    ent.TransformBy(shiftInternal);
            }

            int updated = 0;
            var allSpaces = Layer.LayerDb.Blocks(tr, db, layoutsOnly: false).ToList();
            foreach (var space in allSpaces)
            {
                foreach (ObjectId id in space)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    if (br.BlockTableRecord != btrId && EffectiveBtrId(br) != btrId) continue;

                    br.UpgradeOpen();
                    var (nx, ny) = BkMath.CompensateInsertionPoint(
                        br.Position.X, br.Position.Y,
                        br.ScaleFactors.X, br.ScaleFactors.Y,
                        br.Rotation,
                        localDelta.X, localDelta.Y);
                    var worldShift = new Vector3d(nx - br.Position.X, ny - br.Position.Y, 0);
                    br.Position = new Point3d(nx, ny, br.Position.Z);
                    updated++;
                }
            }
            return updated;
        }

        /// <summary>객체의 경계 상자를 안전하게 구한다</summary>
        public static bool TryGetExtents(Entity ent, out Extents3d ext)
        {
            ext = default;
            if (ent == null) return false;
            try
            {
                ext = ent.GeometricExtents;
                return true;
            }
            catch (System.Exception)
            {
                if (ent is BlockReference br)
                {
                    ext = new Extents3d(br.Position, br.Position);
                    return true;
                }
                return false;
            }
        }

        /// <summary>여러 객체의 전체 경계 상자를 구한다</summary>
        public static bool TryGetCombinedExtents(Transaction tr, IEnumerable<ObjectId> ids, out Extents3d combined)
        {
            combined = default;
            bool any = false;
            foreach (var id in ids)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                if (!TryGetExtents(ent, out var ext)) continue;
                if (!any) { combined = ext; any = true; }
                else combined.AddExtents(ext);
            }
            return any;
        }

        /// <summary>블록 참조의 경계 기준점(9점 또는 삽입점) 월드 좌표를 구한다</summary>
        public static Point3d GetAnchorPoint(BlockReference br, BkAnchor anchor)
        {
            if (br == null) return Point3d.Origin;
            if (anchor == BkAnchor.Insertion || !TryGetExtents(br, out var ext))
                return br.Position;
            var (x, y) = BkMath.AnchorPoint(
                ext.MinPoint.X, ext.MinPoint.Y,
                ext.MaxPoint.X, ext.MaxPoint.Y,
                anchor,
                br.Position.X, br.Position.Y);
            return new Point3d(x, y, br.Position.Z);
        }

        /// <summary>미사용 블록 정의 퍼지</summary>
        public static int PurgeUnusedBlocks(Transaction tr, Database db, IEnumerable<ObjectId> candidates = null)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ids = new ObjectIdCollection();
            if (candidates != null)
            {
                foreach (var id in candidates)
                    if (!id.IsNull && !id.IsErased) ids.Add(id);
            }
            else
            {
                foreach (ObjectId id in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (!btr.IsLayout && !btr.IsFromExternalReference && !btr.IsDependent)
                        ids.Add(id);
                }
            }
            if (ids.Count == 0) return 0;
            db.Purge(ids);
            int purged = 0;
            foreach (ObjectId id in ids)
            {
                if (id.IsErased) continue;
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                btr.Erase();
                purged++;
            }
            return purged;
        }

        /// <summary>외부 DWG 파일을 현재 도면의 블록 정의로 불러온다</summary>
        public static ObjectId ImportDwgAsBlock(Transaction tr, Database targetDb, string dwgPath, string blockName = null, bool overwrite = true)
        {
            if (string.IsNullOrWhiteSpace(dwgPath) || !File.Exists(dwgPath))
                return ObjectId.Null;

            var name = BkMath.SanitizeName(
                string.IsNullOrWhiteSpace(blockName) ? Path.GetFileNameWithoutExtension(dwgPath) : blockName,
                "IMPORT_BLK");
            var bt = (BlockTable)tr.GetObject(targetDb.BlockTableId, OpenMode.ForRead);
            if (bt.Has(name) && !overwrite)
                return bt[name];

            using (var srcDb = new Database(false, true))
            {
                srcDb.ReadDwgFile(dwgPath, FileShare.ReadWrite, false, "");
                srcDb.CloseInput(true);
                return targetDb.Insert(name, srcDb, false);
            }
        }
    }
}
