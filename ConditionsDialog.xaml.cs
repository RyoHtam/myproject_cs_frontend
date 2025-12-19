using ClosedXML.Excel;           // ← NuGet (ClosedXML)
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

using WF = System.Windows.Forms;
using SD = System.Drawing;
using SWM = System.Windows.Media; // WPFの色は Media.Color で統一


namespace DainichiWpf04
{
    public partial class ConditionsDialog : Window
    {

        // 初回表示で計算
        private void DgLots_Loaded(object sender, RoutedEventArgs e) => FitRowsEvenly();

        // サイズが変わるたびに再計算
        private void DgLots_SizeChanged(object sender, SizeChangedEventArgs e) => FitRowsEvenly();
        // 右表の1行
        public class LotRow
        {
            public string? No { get; set; }      // "01"～"10"
            public string? Lot { get; set; }
            public double? Thickness1 { get; set; }
            public double? Thickness2 { get; set; }  // 2枚のときだけ使用
        }

        // 呼び出し元に返す結果
        public class ConditionsResult
        {
            public DateTime MeasureDate { get; set; }
            public string? Company { get; set; }
            public string? Product { get; set; }
            public string? Person { get; set; }
            public string? Electrode { get; set; }   // "φ50" / "φ70" / "φ100"
            public double JudgeMantissa { get; set; }
            public int JudgeExponent { get; set; }  // 9～15
            public int? ConstantTempC { get; set; }  // 30 or 50
            public int Blank { get; set; }          // 1～10
            public int Std { get; set; }          // 1～10
            public string? UnitLabel { get; set; }      // "mm" or "cm"
            public int SheetCount { get; set; }     // 1 or 2
            public ObservableCollection<LotRow>? Lots { get; set; }
        }

        public ConditionsResult? Result { get; private set; }
        private readonly ObservableCollection<LotRow> _rows = new();

        // 担当者Excelの既定パス（必要に応じて変更）
        private readonly string _staffExcelPath =
            System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MasterData.xlsx");

        public ConditionsDialog(string? initialCompany = null,
                                string? initialProduct = null,
                                string? initialPerson = null)
        {
            InitializeComponent();

            // 測定日：今日
            TbDate.Text = DateTime.Now.ToString("yyyy/MM/dd");

            // 既定値
            TbCompany.Text = initialCompany ?? "";
            TbProduct.Text = initialProduct ?? "";

            // 判定値の指数 9～15
            for (int e = 9; e <= 15; e++) CmbJudgeExp.Items.Add(e);
            CmbJudgeExp.SelectedItem = 9;

            // ブランク / Std 1～10
            //for (int i = 1; i <= 10; i++) { CmbBlank.Items.Add(i); CmbStd.Items.Add(i); }
            var numList = new System.Collections.Generic.List<string>();
            numList.Add("-"); // 先頭に "なし"
            for (int i = 1; i <= 10; i++) numList.Add(i.ToString());

            CmbBlank.ItemsSource = numList;
            CmbStd.ItemsSource = numList;


            CmbBlank.SelectedItem = 1; //ブランクコンボボックスの初期値
            CmbStd.SelectedItem = 2; //Stdコンボボックスの初期値

            // Electrode：φ50/70/100
            RbPhi50.IsChecked = true;   // 既定
            // RbPhi70 / RbPhi100 は任意選択
            RbTemp30.IsChecked = true;  // 定温 30℃

            // 単位・シート枚数
            RbUnitMm.IsChecked = true;   // 既定 mm
            RbSheets2.IsChecked = true;  // 既定 2枚

            // 右表 1～10 行
            for (int i = 1; i <= 10; i++)
                _rows.Add(new LotRow { No = i.ToString("00") });

            DgLots.ItemsSource = _rows;
            ApplyUnitHeader();
            ApplySheetColumns();

            // 担当者 Excel から読み込み
            LoadPersonsFromExcel(_staffExcelPath, sheetName: "Staff", columnIndex: 1);
            if (!string.IsNullOrWhiteSpace(initialPerson))
                CmbPerson.Text = initialPerson;


        }

        private void FitRowsEvenly()
        {
            if (DgLots == null) return;
            int count = DgLots.Items.Count;
            if (count <= 0) return;

            // ヘッダーの実高さを取得（fallback は ColumnHeaderHeight）
            double headerH = FindHeaderHeight(DgLots);
            if (double.IsNaN(headerH) || headerH <= 0) headerH = DgLots.ColumnHeaderHeight;

            // 罫線の太さ（上下の境界+行間）を考慮（GridLinesThickness=1想定）
            double line = 1.0; // DataGridの罫線太さは通常1px（必要に応じて調整）
            double gridLines = line * (count + 1); // 上下 + 行間

            // DataGrid の可視高からヘッダーと罫線を引いた残りを行数で割る
            double available = DgLots.ActualHeight - headerH - gridLines - 2; // 枠分ちょい控え
            if (available <= 0) return;

            // 端数が出ると 1px はみ出してスクロールが出やすいので切り捨て
            double rowH = Math.Floor(available / count);
            if (rowH < 16) rowH = 16;

            DgLots.RowHeight = rowH;
        }

        // DataGridColumnHeadersPresenter の ActualHeight を取る
        private static double FindHeaderHeight(DataGrid dg)
        {
            var presenter = FindChild<DataGridColumnHeadersPresenter>(dg);
            return presenter?.ActualHeight ?? double.NaN;
        }

        private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < n; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var r = FindChild<T>(child);
                if (r != null) return r;
            }
            return null;
        }

        // 単位のラジオが変わったら列見出しを更新
        private void Unit_Checked(object sender, RoutedEventArgs e) => ApplyUnitHeader();
        private void ApplyUnitHeader()
        {
            var unit = RbUnitCm.IsChecked == true ? "cm" : "mm";
            ColTh1.Header = $"シート厚({unit})";
            ColTh2.Header = $"シート厚2({unit})";
        }

        // シート枚数：2→列2本 / 1→2列目を隠す
        private void Sheets_Checked(object sender, RoutedEventArgs e) => ApplySheetColumns();
        private void ApplySheetColumns()
        {
            if (RbSheets1.IsChecked == true)
                ColTh2.Visibility = Visibility.Collapsed;
            else
                ColTh2.Visibility = Visibility.Visible;
        }

        // Excel(.xlsx) から担当者名を読み込み（C列3行目を上から順に）
        private void LoadPersonsFromExcel(string path, string sheetName, int columnIndex)
        {
            try
            {
                if (!File.Exists(path)) return; // ← 指定パスにファイルが無ければ何もせず終了
                using var wb = new XLWorkbook(path);// ← Excelブック(.xlsx)を開く（ClosedXML）
                var ws = wb.Worksheet(sheetName);// ← シート名でワークシート取得（例: "Sheet1"）
                var col = ws.Column(3);// ← 列番号でC列オブジェクト取得（1=A, 2=B, ...）
                var names = col.CellsUsed(c => c.Address.RowNumber >= 3)// ←3行目以降の使用セルを列挙
                               .Select(c => (c.GetString() ?? "")// ← セルを文字列として読み出し（nullガード）
                               .Trim())// ← 前後の空白を除去
                               .Where(s => !string.IsNullOrEmpty(s))// ← 空文字は除外
                               .Distinct()// ← 重複を除外
                               .ToList();// ← List<string> に確定
                CmbPerson.ItemsSource = names;
                if (names.Count > 0) CmbPerson.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, $"担当者リストの読込に失敗しました。\n{ex.Message}",
                                "Excel読み込み", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        //チェックボックス切り替え
        private string GetElectrodeText()
        {
            if (RbPhi100.IsChecked == true) return "φ100";
            if (RbPhi70.IsChecked == true) return "φ70";
            return "φ50";
        }

        private int? GetConstTemp()
        {
            if (RbTemp30.IsChecked == true) return 30;
            if (RbTemp50.IsChecked == true) return 50;
            return null;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {

            // ヘルパー関数を用意するか、ここで変換ロジックを書く
            int ParseCombo(object selected)
            {
                if (selected == null) return 0;
                string? s = selected.ToString();
                if (s == "-" || string.IsNullOrEmpty(s)) return 0;
                return int.Parse(s);
            }
            // 判定値
            if (!double.TryParse(TbJudgeMantissa.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var mantissa))
            {
                System.Windows.MessageBox.Show(this, "判定値（左）は数値で入力してください。", "入力エラー",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                TbJudgeMantissa.Focus(); TbJudgeMantissa.SelectAll();
                return;
            }
            if (CmbJudgeExp.SelectedItem is not int exp)
            {
                System.Windows.MessageBox.Show(this, "判定値の指数（右）を選択してください。", "入力エラー",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Result = new ConditionsResult
            {
                MeasureDate = DateTime.Now,
                Company = TbCompany.Text?.Trim() ?? "",
                Product = TbProduct.Text?.Trim() ?? "",
                Person = (CmbPerson.Text ?? "").Trim(),
                Electrode = GetElectrodeText(),
                JudgeMantissa = mantissa,
                JudgeExponent = exp,
                ConstantTempC = GetConstTemp(),
                Blank = ParseCombo(CmbBlank.SelectedItem),
                Std = ParseCombo(CmbStd.SelectedItem),
                UnitLabel = (RbUnitCm.IsChecked == true) ? "cm" : "mm",
                SheetCount = (RbSheets1.IsChecked == true) ? 1 : 2,
                Lots = _rows
            };

            DialogResult = true;
            Close();
        }
    }
}
