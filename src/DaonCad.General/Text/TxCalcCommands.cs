using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxCalcCommands))]

namespace DaonCad.General.Tx
{
    public enum ArithOrder
    {
        [Label("정렬 안 함 (고른 순서)")] Picked,
        [Label("위 → 아래, 같은 줄은 왼쪽부터")] RowsTop,
        [Label("왼쪽 → 오른쪽, 같은 열은 위부터")] ColsTop,
    }

    public sealed class TxArithSettings : TxResultSettings
    {
        [Setting("치수 값도 고르기", "기타", Column = 1)] public bool Dims { get; set; }
        [Setting("+ − 연산은 소수 자리 자동", "기타", Column = 1)] public bool AutoDecimals { get; set; } = true;
        [Setting("결과에 더 연산 (예: /1000)", "기타", Column = 1)] public bool Extra { get; set; }
        [Setting("더 연산 글자", "기타", Column = 1)] public string ExtraOp { get; set; } = "/1000";
        [Setting("산출식도 쓰기 (1.00 + 2.00 = 3.00)", "산출식", Column = 1)] public bool Formula { get; set; }
        [Setting("연산자 앞뒤 빈칸 수", "산출식", Column = 1)] public int OpSpaces { get; set; } = 1;
        [Setting("산출식 순서", "산출식", Column = 1)] public ArithOrder Order { get; set; } = ArithOrder.Picked;
    }

    public sealed class TxPySettings
    {
        [Setting("소수 자리", "변환")] public int Decimals { get; set; } = 2;
        [Setting("천 단위 쉼표", "변환")] public bool Thousands { get; set; } = true;
        [Setting("원래 값 뒤 괄호에 쓰기 (끄면 바꿈)", "변환")] public bool Append { get; set; } = true;
    }

    public enum AddOp
    {
        [Label("더하기 +")] Plus,
        [Label("빼기 −")] Minus,
        [Label("곱하기 ×")] Times,
        [Label("나누기 ÷")] Divide,
    }

    public sealed class TxAddSettings
    {
        [Setting("연산", "숫자 증감", Radio = true)] public AddOp Op { get; set; } = AddOp.Plus;
        [Setting("값", "숫자 증감")] public double Value { get; set; } = 1;
        [Setting("소수 자리 (−1 = 원래 자리)", "숫자 증감")] public int Decimals { get; set; } = -1;
        [Setting("자리 처리", "숫자 증감")] public RoundMode Round { get; set; } = RoundMode.Round;
        [Setting("숫자 인식", "숫자 인식", Column = 1)] public NumPick Pick { get; set; } = NumPick.Last;
        [Setting("앞·뒤 몇 글자", "숫자 인식", Column = 1)] public int PickCount { get; set; } = 3;
        [Setting("지정 글자", "숫자 인식", Column = 1)] public string Marker { get; set; } = "";
        internal NumRule Rule => new NumRule { Pick = Pick, Count = PickCount, Marker = Marker ?? "" };
    }

    public sealed class TxLayerSumSettings
    {
        [Setting("숫자만 있는 문자만", "찾기")] public bool NumbersOnly { get; set; }
        [Setting("레이어만 (쉼표·와일드카드)", "찾기", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("잠긴 레이어 문자 빼기", "찾기")] public bool SkipLocked { get; set; } = true;
        [Setting("합계 소수 자리", "찾기")] public int Decimals { get; set; } = 2;
        [Setting("산출식 열", "표", Column = 1)] public bool Formula { get; set; } = true;
        [Setting("문자 높이", "표", Column = 1, Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("칸 높이 (문자 높이 ×)", "표", Column = 1)] public double RowH { get; set; } = 2.2;
        [Setting("산출식 열 너비 (문자 높이 ×)", "표", Column = 1)] public double FormulaW { get; set; } = 30;
        [Setting("표 문자 레이어", "표", Column = 1, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "G-ANNO-TEXT";
        [Setting("표 선 레이어", "표", Column = 1, Pick = PickKind.Layer)] public string LineLayer { get; set; } = "G-SHET-TABL";
    }

    public sealed class TxSeqSettings
    {
        [Setting("증분", "증가")] public double Step { get; set; } = 1;
        [Setting("숫자 인식", "증가")] public NumPick Pick { get; set; } = NumPick.Last;
        [Setting("앞·뒤 몇 글자", "증가")] public int PickCount { get; set; } = 3;
        [Setting("지정 글자", "증가")] public string Marker { get; set; } = "";
        internal NumRule Rule => new NumRule { Pick = Pick, Count = PickCount, Marker = Marker ?? "" };
    }

    public sealed class TxAffixSettings
    {
        [Setting("머리말", "붙일 글자")] public string Prefix { get; set; } = "";
        [Setting("중간말", "붙일 글자")] public string Middle { get; set; } = "";
        [Setting("중간말 위치 (앞에서 몇 글자 뒤)", "붙일 글자")] public int MiddleAt { get; set; } = 1;
        [Setting("꼬리말", "붙일 글자")] public string Suffix { get; set; } = "";
        [Setting("이미 붙어 있으면 다시 붙이지 않음", "붙일 글자")] public bool SkipIfPresent { get; set; } = true;
    }

    /// <summary>
    /// 문자 › 연산·증감·기타: 사칙연산(TXSUM·TXSUB·TXMUL·TXDIV), 행·열 연산(TXCALC), 수식(TXEXPR), 레이어별 합계(TXLSUM),
    /// ㎡↔평(TXPY·TXM2), 숫자 증감(TXADD), 연속 증가(TXSEQ), 임의 숫자 증가(TXINN), 숫자 채우기(TXFILL), 반올림(TXROUND),
    /// 숫자 다시 매기기(TXSI), 머리말·꼬리말(TXFIX), 천 단위(TXTHOU)
    /// </summary>
    public sealed class TxCalcCommands
    {
        // ── 사칙연산 ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXSUM", CommandFlags.Modal | CommandFlags.UsePickSet)] public void Plus() => Arith('+', "TXSUM", "더하기");
        [CommandMethod("DAONCAD", "TXSUB", CommandFlags.Modal | CommandFlags.UsePickSet)] public void Minus() => Arith('-', "TXSUB", "빼기");
        [CommandMethod("DAONCAD", "TXMUL", CommandFlags.Modal | CommandFlags.UsePickSet)] public void Times() => Arith('*', "TXMUL", "곱하기");
        [CommandMethod("DAONCAD", "TXDIV", CommandFlags.Modal | CommandFlags.UsePickSet)] public void Divide() => Arith('/', "TXDIV", "나누기");

        /// <summary>문자들의 숫자를 순서대로 연산. 순서가 중요한 − × ÷는 하나씩 고른 순서.</summary>
        private static void Arith(char op, string code, string name)
        {
            TxArithSettings s;
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            while (true)
            {
                s = SettingsStore.Load<TxArithSettings>("TXARITH");
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var kw = TxCore.Select($"{name}할 문자 선택 (선택 순서대로 계산)", s.Dims, out ids);
                if (kw == "S") { ShowArith(); continue; }
                if (ids == null) return;
                break;
            }
            var values = new List<double>();
            var spans = new List<NumSpan>();
            var texts = new List<string>();
            Entity first = null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var order = s.Order == ArithOrder.Picked ? ids.ToList() : TxCore.Ordered(tr, ids, s.Order == ArithOrder.RowsTop ? XlTextOrder.RowsTop : XlTextOrder.ColsTop);
                foreach (var id in order)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var t = TxCore.Get(e);
                    var p = TxMath.Pick(t ?? "", s.Rule);
                    if (p.Count == 0) continue;
                    first = first ?? e;
                    values.Add(p.Sum(x => x.Value));
                    spans.AddRange(p);
                }
            }
            if (values.Count == 0) { Acad.Write("\n숫자를 찾지 못했습니다."); return; }
            double r = TxMath.Fold(values, op);
            if (double.IsNaN(r)) { Acad.Write("\n0으로 나눌 수 없습니다."); return; }
            if (s.Extra)
            {
                var e = Acad.GetString($"결과값을 증감할 연산자와 숫자 <{s.ExtraOp}>: ", false)?.Trim();
                if (!string.IsNullOrEmpty(e)) { s.ExtraOp = e; SettingsStore.Save("TXARITH", s); }
                r = TxMath.Extra(r, s.ExtraOp);
            }
            int dec = s.AutoDecimals && (op == '+' || op == '-') ? TxMath.AutoDecimals(spans) : s.Decimals;
            var res = new TxResultSettings { Decimals = dec, Round = s.Round, Thousands = s.Thousands, Prefix = s.Prefix, Suffix = s.Suffix };
            string text = res.Number(r);
            if (s.Formula)
            {
                var sp = new string(' ', Math.Max(0, s.OpSpaces));
                string sym = op == '*' ? "×" : op == '/' ? "÷" : op.ToString();
                text = string.Join(sp + sym + sp, values.Select(v => TxMath.Format(v, dec, s.Round, s.Thousands))) + sp + "=" + sp + TxMath.Format(r, dec, s.Round, s.Thousands);
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) { first = (Entity)tr.GetObject(first.ObjectId, OpenMode.ForRead); TxCore.Output(code, text, first, s, ids); global::DaonCad.Core.AnnotationFont.Commit(tr); }
        }

        private static void ShowArith() =>
            SettingsDialog.Show("TXARITH", "문자 사칙연산", "문자의 숫자(기본: 맨 뒤 숫자)를 고른 순서대로 계산해 새 문자로 쓰거나 기존 문자를 고칩니다. 네 명령이 이 설정을 함께 씁니다.",
                SettingsStore.Load<TxArithSettings>("TXARITH"), new[] { new DialogAction("ok", "확인") });

        // ── TXEXPR 수식 문자 계산 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXEXPR", CommandFlags.Modal)]
        public void Expression()
        {
            TxResultSettings s;
            ObjectId id;
            while (true)
            {
                s = SettingsStore.Load<TxResultSettings>("TXEXPR");
                var o = new PromptEntityOptions("\n수식 문자 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    SettingsDialog.Show("TXEXPR", "수식 문자 계산", "(2×3)+(4×5), 3²+√16, sin(30)처럼 쓴 수식 문자를 계산합니다. 단위·설명 글자는 무시합니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                id = r.ObjectId;
                break;
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                var t = TxCore.Get(e);
                var v = t == null ? null : TxMath.Eval(t);
                if (v == null) { Acad.Write($"\n계산할 수 없는 수식입니다: {t}"); return; }
                TxCore.Output("TXEXPR", s.Number(v.Value), e, s, new[] { id });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── TXCALC 행·열별 사칙연산 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXCALC", CommandFlags.Modal)]
        public void RowColumn()
        {
            var by = Acad.AskKeyword("계산 단위 [열별(C)/행별(R)] <열별>: ", new[] { "C", "R" }, "C");
            if (by == null) return;
            bool cols = by == "C";
            var s = SettingsStore.Load<TxResultSettings>("TXCALC");
            var groups = new List<List<(Point3d p, double v, Entity e)>>();
            var ops = new List<char>();
            while (true)
            {
                var kw = TxCore.Select($"계산할 {(cols ? "열" : "행")} {groups.Count + 1}의 문자 선택 (엔터: 끝)", false, out var ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("TXCALC", "행, 열별 사칙연산", "열(또는 행)마다 문자를 골라 같은 행(열)끼리 사칙연산하고 결과를 씁니다.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null || ids.Length == 0) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var g = new List<(Point3d, double, Entity)>();
                    foreach (var id in ids)
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var v = TxMath.Value(TxCore.Get(e) ?? "", s.Rule);
                        if (v != null) g.Add((TxCore.Center(e), v.Value, e));
                    }
                    groups.Add(g);
                }
                if (groups.Count > 1 || true)
                {
                    var k = Acad.AskKeyword("다음 연산자 [더하기(+)/빼기(-)/곱하기(*)/나누기(/)/완료(=)] <완료>: ", new[] { "+", "-", "*", "/", "=" }, "=");
                    if (k == null) return;
                    if (k == "=") break;
                    ops.Add(k[0]);
                }
            }
            if (groups.Count < 2) { Acad.Write($"\n{(cols ? "열" : "행")}을 두 개 이상 고르세요."); return; }
            // 첫 묶음의 각 문자를 기준으로 같은 행(열)에 있는 다른 묶음 값 찾기
            var first = groups[0];
            double tol = first.Count > 0 ? first.Average(x => TxCore.Height(x.e)) * 0.6 : 1;
            var results = new List<(Point3d at, string text, Entity like)>();
            foreach (var (p, v, e) in first)
            {
                double r = v;
                bool ok = true;
                for (int gi = 1; gi < groups.Count; gi++)
                {
                    var hit = groups[gi].Where(x => Math.Abs(cols ? x.p.Y - p.Y : x.p.X - p.X) <= tol).Select(x => (double?)x.v).FirstOrDefault();
                    if (hit == null) { ok = false; break; }
                    char op = gi - 1 < ops.Count ? ops[gi - 1] : '+';
                    r = TxMath.Fold(new[] { r, hit.Value }, op);
                }
                if (!ok || double.IsNaN(r)) continue;
                results.Add((p, s.Number(r), e));
            }
            if (results.Count == 0) { Acad.Write("\n같은 줄에 맞는 값이 없습니다."); return; }
            Acad.Write($"\n결과 {results.Count}개: {string.Join(", ", results.Take(6).Select(x => x.text))}{(results.Count > 6 ? " …" : "")}");
            var t = Acad.AskKeyword("결과 쓰기 [결과 문자들 고르기(T)/옆에 새로 쓰기(N)] <옆에 새로 쓰기>: ", new[] { "T", "N" }, "N");
            if (t == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (t == "T")
                {
                    var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n결과를 넣을 문자들 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
                    if (r.Status != PromptStatus.OK) return;
                    var targets = r.Value.GetObjectIds().Select(i => (Entity)tr.GetObject(i, OpenMode.ForWrite)).ToList();
                    int n = 0;
                    foreach (var (p, text, _) in results)
                    {
                        var tg = targets.OrderBy(x => cols ? Math.Abs(TxCore.Center(x).Y - p.Y) : Math.Abs(TxCore.Center(x).X - p.X)).FirstOrDefault();
                        if (tg == null) continue;
                        TxCore.Set(tg, text); targets.Remove(tg); n++;
                    }
                    Acad.Write($"\n결과 {n}개를 넣었습니다.");
                }
                else
                {
                    var o = Acad.GetDouble(cols ? "결과를 쓸 X 위치까지 거리 (마지막 열에서 오른쪽으로)" : "결과를 쓸 Y 위치까지 거리 (마지막 행에서 아래로)", 10);
                    if (o == null) return;
                    var last = groups[groups.Count - 1];
                    double baseX = last.Count > 0 ? last.Max(x => x.p.X) : 0, baseY = last.Count > 0 ? last.Min(x => x.p.Y) : 0;
                    foreach (var (p, text, like) in results)
                    {
                        var at = cols ? new Point3d(baseX + o.Value, p.Y, 0) : new Point3d(p.X, baseY - o.Value, 0);
                        TxCore.NewText(tr, text, at, TxCore.Height(like), TxCore.Rotation(like), like.Layer, ObjectId.Null, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
                    }
                    Acad.Write($"\n결과 {results.Count}개를 썼습니다.");
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── TXLSUM 레이어별 문자 합계 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "TXLSUM", CommandFlags.Modal)]
        public void LayerSum()
        {
            TxLayerSumSettings s;
            ObjectId[] ids;
            while (true)
            {
                s = SettingsStore.Load<TxLayerSumSettings>("TXLSUM");
                var kw = TxCore.Select("합계 낼 문자들 선택", false, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("TXLSUM", "레이어별 문자 내용 합계", "고른 문자들을 레이어별로 더해 표(레이어·산출식·합계)로 그립니다.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            var layers = (s.Layers ?? "").Trim();
            var sums = new SortedDictionary<string, (double sum, List<string> parts)>(Layer.LayerNaming.NaturalComparer.Instance);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var locked = s.SkipLocked ? Layer.LayerDb.Locked(tr, Acad.Db) : new HashSet<string>();
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (locked.Contains(e.Layer)) continue;
                    if (layers.Length > 0 && !Fr.FrameCommands.Like(e.Layer, layers)) continue;
                    var txt = TxCore.Get(e) ?? "";
                    if (s.NumbersOnly && XlText.Number(txt) == null) continue;
                    double v = TxMath.Value(txt, new NumRule()) ?? 0;
                    if (!sums.TryGetValue(e.Layer, out var cur)) cur = (0, new List<string>());
                    cur.parts.Add(TxMath.Format(v, Math.Max(0, TxMath.AutoDecimals(TxMath.Numbers(txt))), RoundMode.Round));
                    sums[e.Layer] = (cur.sum + v, cur.parts);
                }
            }
            if (sums.Count == 0) { Acad.Write("\n합계 낼 문자가 없습니다."); return; }
            var at = Acad.GetPoint("표 삽입점 (왼쪽 위)");
            if (at == null) return;
            var ip = at.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            double h = s.Height;
            var heads = s.Formula ? new[] { "레이어", "산출식", "합계" } : new[] { "레이어", "합계" };
            var rows = sums.Select(kv => s.Formula
                ? new[] { kv.Key, string.Join(" + ", kv.Value.parts), TxMath.Format(kv.Value.sum, s.Decimals, RoundMode.Round, true) }
                : new[] { kv.Key, TxMath.Format(kv.Value.sum, s.Decimals, RoundMode.Round, true) }).ToList();
            rows.Add(s.Formula ? new[] { "합계", "", TxMath.Format(sums.Values.Sum(v => v.sum), s.Decimals, RoundMode.Round, true) }
                               : new[] { "합계", TxMath.Format(sums.Values.Sum(v => v.sum), s.Decimals, RoundMode.Round, true) });
            var t = new XlTable(rows.Count + 1, heads.Length);
            for (int c = 0; c < heads.Length; c++)
            {
                t.Cells[0, c].Text = heads[c];
                bool formula = s.Formula && c == 1;
                t.ColW[c] = formula ? s.FormulaW * h : Math.Max(6, rows.Max(r => XlIo.Width(r[c])) * 0.75 + 2) * h;
            }
            for (int r = 0; r < rows.Count; r++) for (int c = 0; c < heads.Length; c++) t.Cells[r + 1, c].Text = rows[r][c];
            for (int r = 0; r < t.Rows; r++) t.RowH[r] = h * s.RowH;
            t.AllBorders(true);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new Co.CoordDraw(tr);
                var xs = t.Xs(ip.X); var ys = t.Ys(ip.Y);
                foreach (var (ax, ay, bx, by) in t.Segments(xs, ys)) d.Line(new Point3d(ax, ay, 0), new Point3d(bx, by, 0), s.LineLayer);
                for (int r = 0; r < t.Rows; r++)
                    for (int c = 0; c < t.Cols; c++)
                    {
                        var text = t.Cells[r, c].Text;
                        if (text.Length == 0) continue;
                        bool right = r > 0 && c == t.Cols - 1;
                        var p = right ? new Point3d(xs[c + 1] - h * 0.5, (ys[r] + ys[r + 1]) / 2, 0) : new Point3d((xs[c] + xs[c + 1]) / 2, (ys[r] + ys[r + 1]) / 2, 0);
                        // 산출식이 열보다 길면 줄여 쓴다 (폭 비율)
                        double w = 1;
                        double est = XlIo.Width(text) * h * 0.75;
                        if (est > t.ColW[c] - h) w = Math.Max(0.4, (t.ColW[c] - h) / est);
                        d.Text(text, p, h, w, "", s.TextLayer, right ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter);
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n레이어 {sums.Count}개 합계 표를 그렸습니다.");
        }

        // ── ㎡ ↔ 평 ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXPY", CommandFlags.Modal | CommandFlags.UsePickSet)] public void ToPyeong() => Area(true);
        [CommandMethod("DAONCAD", "TXM2", CommandFlags.Modal | CommandFlags.UsePickSet)] public void ToM2() => Area(false);

        private static void Area(bool toPy)
        {
            var code = toPy ? "TXPY" : "TXM2";
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            while (true)
            {
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var kw = TxCore.Select(toPy ? "㎡ → 평 바꿀 문자 선택" : "평 → ㎡ 바꿀 문자 선택", false, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show(code, toPy ? "㎡ → 평 변환" : "평 → ㎡ 변환", "문자의 숫자(맨 뒤 숫자)를 1평 = 3.305785㎡로 바꿉니다.",
                        SettingsStore.Load<TxPySettings>(code), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<TxPySettings>(code);
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var t = TxCore.Get(e);
                    var p = TxMath.Pick(t ?? "", new NumRule());
                    if (p.Count == 0) continue;
                    var span = p[0];
                    double v = toPy ? TxMath.ToPyeong(span.Value) : TxMath.ToM2(span.Value);
                    var num = TxMath.Format(v, s.Decimals, RoundMode.Round, s.Thousands);
                    string nt;
                    if (s.Append) nt = t + (toPy ? $" ({num}평)" : $" ({num}㎡)");
                    else
                    {
                        nt = TxMath.Replace(t, span, num);
                        nt = toPy ? nt.Replace("㎡", "평").Replace("m2", "평").Replace("M2", "평") : nt.Replace("평", "㎡").Replace("py", "㎡");
                    }
                    if (TxCore.Set(e, nt)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 바꿨습니다.");
        }

        // ── TXADD 숫자 증감 ──────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXADD", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AddValue()
        {
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            TxAddSettings s;
            while (true)
            {
                s = SettingsStore.Load<TxAddSettings>("TXADD");
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var sym = s.Op == AddOp.Plus ? "+" : s.Op == AddOp.Minus ? "−" : s.Op == AddOp.Times ? "×" : "÷";
                var kw = TxCore.Select($"숫자를 {sym}{s.Value} 할 문자 선택", true, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("TXADD", "숫자 증감", "고른 문자들의 숫자에 같은 값을 더하거나 빼고 곱하거나 나눕니다. 나머지 글자와 0 채움은 그대로 둡니다.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            Func<double, double> f = s.Op == AddOp.Plus ? (Func<double, double>)(v => v + s.Value) : s.Op == AddOp.Minus ? v => v - s.Value
                : s.Op == AddOp.Times ? (Func<double, double>)(v => v * s.Value) : v => s.Value == 0 ? v : v / s.Value;
            int n = Apply(ids, t => TxMath.Apply(t, s.Rule, f, s.Decimals, s.Round));
            Acad.Write($"\n문자 {n}개를 바꿨습니다.");
        }

        /// <summary>문자들 내용을 함수로 바꾼다. 바뀐 개수.</summary>
        internal static int Apply(IEnumerable<ObjectId> ids, Func<string, string> f)
        {
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var t = TxCore.Get(e);
                    if (t == null) continue;
                    if (TxCore.Set(e, f(t))) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return n;
        }

        // ── TXROUND 반올림·올림·내림 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXROUND", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RoundNumbers()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            TxAddSettings s;
            while (true)
            {
                s = SettingsStore.Load<TxAddSettings>("TXROUND");
                // 처음 쓰면 소수 2자리 (숫자 증감과 같은 설정 형식이라 기본값이 '원래 자리'임)
                if (!System.IO.File.Exists(System.IO.Path.Combine(SettingsStore.Folder, "TXROUND.ini"))) { s.Decimals = 2; SettingsStore.Save("TXROUND", s); }
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var kw = TxCore.Select($"{LabelAttribute.Of(s.Round)}할 문자 선택 (소수 {s.Decimals}자리)", true, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("TXROUND", "숫자 반올림, 올림, 내림", "소수 자리와 자리 처리만 씁니다 (연산·값은 쓰지 않음). 음수 자리는 10·100 단위.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            int dec = s.Decimals;   // 음수 = 10·100 단위
            int n = Apply(ids, t => TxMath.Apply(t, s.Rule, v => v, dec, s.Round, false));
            Acad.Write($"\n문자 {n}개를 바꿨습니다.");
        }

        // ── TXSEQ 연속 숫자 증가 (복사하며) ────────────────────────────────

        [CommandMethod("DAONCAD", "TXSEQ", CommandFlags.Modal)]
        public void Sequence()
        {
            var s = SettingsStore.Load<TxSeqSettings>("TXSEQ");
            var id = TxCore.PickOne($"증가 시작 문자 선택 (증분 {s.Step})");
            if (id.IsNull) return;
            var basePt = Acad.GetPoint("복사 기준점");
            if (basePt == null) return;
            int k = 1;
            while (true)
            {
                var o = new PromptPointOptions($"\n{k}번째 복사 위치 [증분 변경(I)] <끝>: ") { BasePoint = basePt.Value, UseBasePoint = true, AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("I");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var st = Acad.GetDouble("증분", s.Step);
                    if (st != null) { s.Step = st.Value; SettingsStore.Save("TXSEQ", s); }
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var src = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var t = TxMath.Apply(TxCore.Get(src), s.Rule, v => v + s.Step * k, -1, RoundMode.Round);
                    var u = Acad.Ed.CurrentUserCoordinateSystem;
                    var d = r.Value.TransformBy(u) - basePt.Value.TransformBy(u);
                    TxCore.CopyLike(tr, src, t, TxCore.Anchor(src) + d);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                k++;
            }
        }

        // ── TXINN 임의 숫자 증가 (원하는 숫자 고르기) ─────────────────────────

        [CommandMethod("DAONCAD", "TXINN", CommandFlags.Modal)]
        public void PickNumber()
        {
            var s = SettingsStore.Load<TxSeqSettings>("TXINN");
            var id = TxCore.PickOne("숫자를 늘릴 문자 선택");
            if (id.IsNull) return;
            string text;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) text = TxCore.Get((Entity)tr.GetObject(id, OpenMode.ForRead));
            var nums = TxMath.Numbers(text);
            if (nums.Count == 0) { Acad.Write("\n숫자가 없는 문자입니다."); return; }
            int which = nums.Count - 1;
            if (nums.Count > 1)
            {
                var list = nums.Select((n, i) => $"{i + 1}: {n.Raw}  ({text.Substring(0, n.Start)}[{n.Raw}]{text.Substring(n.Start + n.Length)})").ToList();
                which = Acad.IsConsole ? nums.Count - 1 : ListPicker.ChooseOne("늘릴 숫자", list);
                if (which < 0) return;
            }
            var span = nums[which];
            var mode = Acad.AskKeyword($"[{span.Raw}] 늘리기 [복사하며(C)/기존 문자 고치기(E)] <복사하며>: ", new[] { "C", "E" }, "C");
            if (mode == null) return;
            var st = Acad.GetDouble("증분", s.Step);
            if (st == null) return;
            s.Step = st.Value; SettingsStore.Save("TXINN", s);
            string Next(int k) => TxMath.Replace(text, span, Pad(span, span.Value + s.Step * k));
            if (mode == "E")
            {
                int k = 1;
                while (true)
                {
                    var t = TxCore.PickOne($"{k}번째로 고칠 문자 선택 (엔터: 끝)", true);
                    if (t.IsNull) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction()) { TxCore.Set((Entity)tr.GetObject(t, OpenMode.ForWrite), Next(k)); global::DaonCad.Core.AnnotationFont.Commit(tr); }
                    k++;
                }
                return;
            }
            var bp = Acad.GetPoint("복사 기준점");
            if (bp == null) return;
            for (int k = 1; ; k++)
            {
                var r = Acad.Ed.GetPoint(new PromptPointOptions($"\n{k}번째 복사 위치 <끝>: ") { BasePoint = bp.Value, UseBasePoint = true, AllowNone = true });
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var src = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var u = Acad.Ed.CurrentUserCoordinateSystem;
                    TxCore.CopyLike(tr, src, Next(k), TxCore.Anchor(src) + (r.Value.TransformBy(u) - bp.Value.TransformBy(u)));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        private static string Pad(NumSpan n, double v)
        {
            var nv = TxMath.Format(v, n.Decimals, RoundMode.Round, n.Raw.Contains(","));
            var digits = n.Raw.TrimStart('-').Split('.')[0].Replace(",", "");
            if (digits.Length > 1 && digits[0] == '0' && !nv.StartsWith("-"))
            {
                var parts = nv.Split('.');
                parts[0] = parts[0].PadLeft(digits.Length, '0');
                nv = string.Join(".", parts);
            }
            return nv;
        }

        // ── TXFILL 숫자 채우기 (끌어서·간격) ──────────────────────────────────

        [CommandMethod("DAONCAD", "TXFILL", CommandFlags.Modal)]
        public void Fill()
        {
            var s = SettingsStore.Load<TxSeqSettings>("TXFILL");
            var id = TxCore.PickOne($"채우기 시작 문자 선택 (증분 {s.Step})");
            if (id.IsNull) return;
            Point3d a;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) a = TxCore.Anchor((Entity)tr.GetObject(id, OpenMode.ForRead));
            var mode = Acad.AskKeyword("채우기 [끝 점까지 개수로(C)/간격으로(D)] <끝 점까지 개수로>: ", new[] { "C", "D" }, "C");
            if (mode == null) return;
            var u = Acad.Ed.CurrentUserCoordinateSystem;
            var end = Acad.Ed.GetPoint(new PromptPointOptions(mode == "C" ? "\n마지막 문자 위치: " : "\n두 번째 문자 위치 (간격·방향): ") { BasePoint = a.TransformBy(u.Inverse()), UseBasePoint = true });
            if (end.Status != PromptStatus.OK) return;
            var e = end.Value.TransformBy(u);
            var cnt = Acad.Ed.GetInteger(new PromptIntegerOptions(mode == "C" ? "\n전체 개수 (시작 포함)" : "\n더 만들 개수") { DefaultValue = 5, UseDefaultValue = true, LowerLimit = mode == "C" ? 2 : 1 });
            if (cnt.Status != PromptStatus.OK) return;
            int n = cnt.Value;
            var step = mode == "C" ? (e - a) / (n - 1) : e - a;
            int made = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var src = (Entity)tr.GetObject(id, OpenMode.ForRead);
                int count = mode == "C" ? n - 1 : n;
                for (int k = 1; k <= count; k++)
                {
                    TxCore.CopyLike(tr, src, TxMath.Apply(TxCore.Get(src), s.Rule, v => v + s.Step * k, -1, RoundMode.Round), a + step * k);
                    made++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {made}개를 채웠습니다.");
        }

        // ── TXSI 문자 숫자 다시 매기기 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "TXSI", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Renumber()
        {
            var s = SettingsStore.Load<TxSeqSettings>("TXSI");
            var kw = TxCore.Select($"숫자를 차례로 매길 문자들 선택 (위 → 아래, 증분 {s.Step})", false, out var ids, ("O", "순서 하나씩(O)"));
            List<ObjectId> order;
            if (kw == "S")
            {
                SettingsDialog.Show("TXSI", "문자 내용 숫자 증가", "고른 문자들을 위 → 아래(같은 줄은 왼쪽부터) 순서로, 첫 문자의 숫자부터 증분만큼 차례로 고칩니다.", s, new[] { new DialogAction("ok", "확인") });
                return;
            }
            if (kw == "O")
            {
                order = new List<ObjectId>();
                while (true)
                {
                    var p = TxCore.PickOne($"{order.Count + 1}번째 문자 (엔터: 끝)", true);
                    if (p.IsNull) break;
                    if (!order.Contains(p)) order.Add(p);
                }
            }
            else
            {
                if (ids == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction()) order = TxCore.Ordered(tr, ids, XlTextOrder.RowsTop);
            }
            if (order.Count < 2) return;
            string first;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) first = TxCore.Get((Entity)tr.GetObject(order[0], OpenMode.ForRead));
            var start = TxMath.Pick(first, s.Rule).FirstOrDefault();
            if (start.Raw == null) { Acad.Write("\n첫 문자에 숫자가 없습니다."); return; }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                for (int i = 1; i < order.Count; i++)
                {
                    var e = (Entity)tr.GetObject(order[i], OpenMode.ForRead);
                    var t = TxCore.Get(e);
                    var span = TxMath.Pick(t, s.Rule).FirstOrDefault();
                    if (span.Raw == null) continue;
                    if (TxCore.Set(e, TxMath.Replace(t, span, Pad(start, start.Value + s.Step * i)))) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개 숫자를 다시 매겼습니다.");
        }

        // ── TXFIX 머리말·꼬리말, TXTHOU 천 단위 ─────────────────────────────

        [CommandMethod("DAONCAD", "TXFIX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Affix()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            TxAffixSettings s;
            while (true)
            {
                s = SettingsStore.Load<TxAffixSettings>("TXFIX");
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var kw = TxCore.Select($"붙일 문자 선택 (머리말 '{s.Prefix}' 꼬리말 '{s.Suffix}')", true, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("TXFIX", "문자 머리말/꼬리말", "고른 문자들 앞·중간·뒤에 글자를 붙입니다. 빈칸도 붙일 수 있습니다.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            int n = Apply(ids, t =>
            {
                string p = s.Prefix ?? "", x = s.Suffix ?? "";
                if (s.SkipIfPresent) { if (p.Length > 0 && t.StartsWith(p)) p = ""; if (x.Length > 0 && t.EndsWith(x)) x = ""; }
                return TxMath.Affix(t, p, s.Middle, s.MiddleAt, x);
            });
            Acad.Write($"\n문자 {n}개에 붙였습니다.");
        }

        [CommandMethod("DAONCAD", "TXTHOU", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ThousandsCmd()
        {
            var k = Acad.AskKeyword("천 단위 쉼표 [넣기(A)/빼기(R)] <넣기>: ", new[] { "A", "R" }, "A");
            if (k == null) return;
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n문자 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            int n = Apply(ids, t => TxMath.Thousands(t, k == "A"));
            Acad.Write($"\n문자 {n}개를 바꿨습니다.");
        }
    }
}
