using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerWalkCommand))]

namespace DaonCad.General.Layer
{
    public sealed class LayerWalkCommand
    {
        private static LayerWalkWindow _open;

        /// <summary>LYWALK 레이어별 보기 — 창을 띄워 둔 채 목록에서 고른 레이어만 켜거나 끈다</summary>
        [CommandMethod("DAONCAD", "LYWALK", CommandFlags.Modal)]
        public void Walk()
        {
            if (Acad.IsConsole) { Acad.Write("\n레이어별 보기는 화면이 있는 AutoCAD에서만 쓸 수 있습니다."); return; }
            Show();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Show()
        {
            if (_open != null) { _open.Activate(); return; }
            _open = LayerWalkWindow.Create(Acad.Doc.Database);
            _open.Closed += (s, e) => _open = null;
            AcApp.ShowModelessWindow(_open);
        }
    }

    /// <summary>
    /// 레이어별 보기 창. 목록 선택이 바뀔 때마다 도면에 바로 적용한다.
    /// 처음 상태를 기억해 두었다가 [닫을 때 레이어 상태 복원]이면 되돌린다.
    /// </summary>
    public sealed class LayerWalkWindow : Window
    {
        private Database _db;
        private List<LayerState> _original;
        private readonly ListBox _list = new ListBox();
        private readonly TextBox _search = new TextBox();
        private readonly TextBox _contains = new TextBox();
        private RadioButton _modeOn;
        private CheckBox _noXref, _restore;
        private bool _busy;

        /// <summary>창 만들기 (띄우지는 않음). db가 null이면 미리보기용 예시 목록.</summary>
        public static LayerWalkWindow Create(Database db, IList<string> sample = null)
        {
            var w = new LayerWalkWindow { _db = db };
            w.Build();
            if (db != null)
            {
                using (var tr = db.TransactionManager.StartTransaction())
                    w._original = LayerAccess.Read(tr, db);
            }
            else w._original = (sample ?? new string[0]).Select(n => new LayerState { Name = n }).ToList();
            w.Fill();
            return w;
        }

        private void Build()
        {
            Title = "다온CAD — 레이어별 보기";
            Width = 360; Height = 600; MinWidth = 300; MinHeight = 360;
            WindowStyle = WindowStyle.ToolWindow;
            Background = Neon.B(Neon.Bg);
            Foreground = Neon.B(Neon.Ink);
            FontFamily = Neon.Body;
            ShowInTaskbar = false;

            var root = new DockPanel { Margin = new Thickness(10) };
            var top = new StackPanel();
            top.Children.Add(new TextBlock { Text = "레이어별 보기", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Neon.B(Neon.Cyan), Margin = new Thickness(2, 0, 0, 6) });
            _modeOn = Neon.Radio("선택한 레이어만 켜기", "walk", true);
            var modeOff = Neon.Radio("선택한 레이어만 끄기", "walk", false);
            _modeOn.Checked += (s, e) => Apply();
            modeOff.Checked += (s, e) => Apply();
            top.Children.Add(_modeOn);
            top.Children.Add(modeOff);

            Dress(_search, "목록 검색");
            _search.Margin = new Thickness(0, 8, 0, 4);
            _search.TextChanged += (s, e) => Fill();
            top.Children.Add(_search);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var row = new DockPanel();
            var on = Neon.Button("켜기", Neon.Cyan);
            var off = Neon.Button("끄기", Neon.Magenta);
            on.Margin = off.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(off, Dock.Right);
            DockPanel.SetDock(on, Dock.Right);
            row.Children.Add(off);
            row.Children.Add(on);
            Dress(_contains, "포함 글자 (AAA,BBB)");
            row.Children.Add(_contains);
            on.Click += (s, e) => SelectContains(true);
            off.Click += (s, e) => SelectContains(false);
            bottom.Children.Add(new TextBlock { Text = "특정 글자 포함 레이어만", Foreground = Neon.B(Neon.Dim), FontSize = 11, Margin = new Thickness(2, 0, 0, 2) });
            bottom.Children.Add(row);

            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (text, act) in new (string, Action)[]
                     {
                         ("도면에서 선택", PickFromDrawing),
                         ("모두 선택", () => { _list.SelectAll(); }),
                         ("선택 해제", () => { _list.UnselectAll(); }),
                         ("처음 상태로", RestoreNow),
                     })
            {
                var b = Neon.Button(text, Neon.Teal);
                b.Margin = new Thickness(0, 0, 4, 4);
                b.Click += (s, e) => act();
                buttons.Children.Add(b);
            }
            bottom.Children.Add(buttons);
            _noXref = Neon.CheckBox("외부참조 레이어는 목록에서 제외", true);
            _noXref.Checked += (s, e) => Fill();
            _noXref.Unchecked += (s, e) => Fill();
            _restore = Neon.CheckBox("닫을 때 레이어 상태 복원", true);
            bottom.Children.Add(_noXref);
            bottom.Children.Add(_restore);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            _list.SelectionMode = System.Windows.Controls.SelectionMode.Extended;
            _list.Background = Neon.B(Neon.Panel);
            _list.Foreground = Neon.B(Neon.Ink);
            _list.BorderBrush = Neon.B(Neon.Line);
            _list.FontFamily = Neon.Mono;
            _list.SelectionChanged += (s, e) => Apply();
            root.Children.Add(_list);

            Content = root;
            Closing += (s, e) => { if (_restore.IsChecked == true) RestoreNow(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }

        private static void Dress(TextBox t, string tip)
        {
            t.Background = Neon.B(Neon.Panel);
            t.Foreground = Neon.B(Neon.Ink);
            t.CaretBrush = Neon.B(Neon.Cyan);
            t.BorderBrush = Neon.B(Neon.Line);
            t.Padding = new Thickness(5, 3, 5, 3);
            t.ToolTip = tip;
        }

        private IEnumerable<string> Visible() =>
            _original.Where(l => !(_noXref.IsChecked == true && l.IsXref))
                .Where(l => _search.Text.Trim().Length == 0 || l.Name.IndexOf(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(l => l.Name).OrderBy(n => n, LayerNaming.NaturalComparer.Instance);

        private void Fill()
        {
            if (_original == null) return;
            _busy = true;
            var keep = new HashSet<string>(_list.SelectedItems.Cast<string>());
            _list.Items.Clear();
            foreach (var n in Visible())
            {
                _list.Items.Add(n);
                if (keep.Contains(n)) _list.SelectedItems.Add(n);
            }
            _busy = false;
        }

        private void SelectContains(bool on)
        {
            _busy = true;
            _modeOn.IsChecked = on;
            _list.UnselectAll();
            foreach (string n in _list.Items)
                if (LayerRules.NameMatches(n, _contains.Text)) _list.SelectedItems.Add(n);
            _busy = false;
            Apply();
        }

        /// <summary>목록의 레이어: 선택한 것은 켜고(또는 끄고) 나머지는 반대로. 목록에 없는 레이어는 그대로.</summary>
        private void Apply()
        {
            if (_busy || _db == null || _list.SelectedItems.Count == 0) return;
            var picked = new HashSet<string>(_list.SelectedItems.Cast<string>(), StringComparer.OrdinalIgnoreCase);
            bool modeOn = _modeOn.IsChecked == true;
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.Database != _db) return;
            using (doc.LockDocument())
            using (var tr = _db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(_db.LayerTableId, OpenMode.ForRead);
                foreach (string n in _list.Items)
                {
                    if (!lt.Has(n)) continue;
                    bool on = picked.Contains(n) == modeOn;
                    var rec = (LayerTableRecord)tr.GetObject(lt[n], OpenMode.ForRead);
                    if (rec.IsOff == !on) continue;
                    rec.UpgradeOpen();
                    rec.IsOff = !on;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            doc.Editor.UpdateScreen();
        }

        private void RestoreNow()
        {
            if (_db == null || _original == null) return;
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.Database != _db) return;
            using (doc.LockDocument())
            using (var tr = _db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(_db.LayerTableId, OpenMode.ForRead);
                foreach (var l in _original)
                {
                    if (!lt.Has(l.Name)) continue;
                    var rec = (LayerTableRecord)tr.GetObject(lt[l.Name], OpenMode.ForRead);
                    if (rec.IsOff == !l.On) continue;
                    rec.UpgradeOpen();
                    rec.IsOff = !l.On;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            doc.Editor.UpdateScreen();
        }

        private void PickFromDrawing()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.Database != _db) return;
            Hide();
            try
            {
                var r = doc.Editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어를 고를 객체 선택: " });
                if (r.Status != PromptStatus.OK) return;
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var tr = _db.TransactionManager.StartTransaction())
                    foreach (var id in r.Value.GetObjectIds()) set.Add(((Entity)tr.GetObject(id, OpenMode.ForRead)).Layer);
                _busy = true;
                _list.UnselectAll();
                foreach (string n in _list.Items) if (set.Contains(n)) _list.SelectedItems.Add(n);
                _busy = false;
                Apply();
            }
            finally { Show(); }
        }
    }
}
