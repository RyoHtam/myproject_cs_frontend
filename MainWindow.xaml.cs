using ClosedXML.Excel;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using SD = System.Drawing;
using SWM = System.Windows.Media;// python のimport xxx as yyy に相当

using Microsoft.Win32;
using System.IO;


namespace DainichiWpf04
{
    public partial class MainWindow : Window
    {


        // ---------------------------------------------------------
        // ■ フィールド変数の定義
        // ---------------------------------------------------------
        #region
        //【表のデータリスト】
        // ObservableCollection は、このリストにデータを追加/削除すると
        // 自動的に画面の表も増減してくれる便利なリストです。
        private System.Collections.ObjectModel.ObservableCollection<MeasureResultData> _measureResults
            = new System.Collections.ObjectModel.ObservableCollection<MeasureResultData>();

        //【現在の測定条件】
        // 「条件設定」画面で決めた内容（会社名とか判定基準とか）を
        // 後で計算に使うために、ここに一時保存しておきます。
        private ConditionsDialog.ConditionsResult? _currentCondition;


        //抵抗残率グラフ（RrPlot）のY軸を保持
        private LinearAxis? _rrYAxis;

        // 保持（現在色）
        private SWM.Color _vrBg, _vrGrid, _vrLine, _rrBg, _rrGrid, _rrLine;


        // 「メニューで既にOKが押されたか」を記憶（×クリック時の重複ダイアログ防止）
        private bool _exitConfirmed = false;

        // ひな型ファイルのパス（実行ファイルと同じ場所の "Template.xlsx" を探す）
        private string TemplatePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Template.xlsx");

        // ★ここに追加：現在開いているファイルのパス
        private string _currentFilePath = "";

        // ★追加：測定設定（電圧、時間など）を保持する変数
        // 初期値を入れておきます
        private double _settingVoltage = 500;   // 印可電圧(V)
        private int _settingChargeSec = 3;      // チャージ時間(秒)
        private int _settingRetry = 1;          // リトライ回数
        private AverageMode _settingAvgMode = AverageMode.Off; // 平均モード
        private int _settingAvgCount = 2;       // 平均回数

        // ★追加：測定中断用のトークンソース
        private System.Threading.CancellationTokenSource? _cancellationTokenSource;

        // ★追加：通信マネージャー
        private DeviceConnectionManager _deviceMgr = new DeviceConnectionManager();

        #endregion


        // コンストラクタ（MainWindowの初期化処理）
        public MainWindow()
        {
            InitializeComponent();

            // 保存済みのチャート色を読み込み（未保存時はデフォルト値）
            (_vrBg, _vrGrid, _vrLine, _rrBg, _rrGrid, _rrLine) = ChartColorStore.LoadOrDefaults();

            VrPlot.Model = CreateVrPlotModel();
            RrPlot.Model = CreateRrPlotModel();

            ApplyChartColors();   //起動時に色を反映

            var comboItems = new System.Collections.Generic.List<string>();
            comboItems.Add("-"); // なし
            for (int i = 1; i <= 10; i++) comboItems.Add(i.ToString());

            BlankCombo.ItemsSource = comboItems;
            StdCombo.ItemsSource = comboItems;

            BlankCombo.SelectedIndex = 0; // 初期値 "-"
            StdCombo.SelectedIndex = 0;   // 初期値 "-"

            BlankCombo.SelectedItem = 1;  // 初期選択
            StdCombo.SelectedItem = 2;  // 初期選択

            // 表を空のデータで準備する
            // 最初に1行目～10行目の空データを作ってリストに入れます
            for (int i = 1; i <= 10; i++)
            {
                // "00" は 01, 02... と2桁で表示する書き方です
                _measureResults.Add(new MeasureResultData { No = i.ToString("00") });
            }

            // ★重要：画面の表（MainDataGrid）に、このリストをセットします！
            // ※XAMLのDataGridに x:Name="MainDataGrid" と名前を付けておいてください
            // （もし名前が違う場合は、その名前に合わせてください）
            if (MainDataGrid != null)
            {
                MainDataGrid.ItemsSource = _measureResults;
            }

            //起動時に自動接続を開始
            ConnectDevicesAsync();
        }

        // ---------------------------------------------------------
        // ■ 共通関数
        // ---------------------------------------------------------
        #region

        // ■ 中央バナーのメッセージ更新
        private void SetCenterMessage(string text, bool isError = false, bool isActive = false)
        {
            if (MsgText == null || MsgBorder == null) return;

            MsgText.Text = text;

            if (isError)
            {
                // エラー時：背景赤、文字白
                MsgBorder.Background = new SWM.SolidColorBrush(SWM.Colors.Red);
                MsgText.Foreground = new SWM.SolidColorBrush(SWM.Colors.White);
            }
            else if (isActive)
            {
                // 測定中：背景薄黄色、文字青
                MsgBorder.Background = new SWM.SolidColorBrush(SWM.Color.FromRgb(255, 255, 200));
                MsgText.Foreground = new SWM.SolidColorBrush(SWM.Colors.Blue);
            }
            else
            {
                // 待機時：背景白、文字濃い青（デフォルト）
                MsgBorder.Background = new SWM.SolidColorBrush(SWM.Colors.White);
                MsgText.Foreground = new SWM.SolidColorBrush(SWM.Color.FromRgb(0, 51, 153)); // #003399
            }
        }

        // ■ 抵抗残率の計算処理 (対ブランク、対STD、対前データ)

        // 指定したNo(1～10)の体積抵抗値を取得するヘルパー
        private double? GetVolumeResistivity(int logNo)
        {
            if (logNo < 1 || logNo > _measureResults.Count) return null;

            var row = _measureResults[logNo - 1];
            if (double.TryParse(row.VolumeResistivity, out double val))
            {
                return val;
            }
            return null;
        }

        // 全行の残率を再計算するメソッド
        private void CalculateRatios()
        {
            if (_currentCondition == null) return;

            // 1. 基準となる値（ブランク、STD）を取得
            // ※まだ測定されていない場合は null になります
            double? blankVal = GetVolumeResistivity(_currentCondition.Blank);
            double? stdVal = GetVolumeResistivity(_currentCondition.Std);

            for (int i = 0; i < _measureResults.Count; i++)
            {
                var row = _measureResults[i];

                // 計算前に一旦クリア
                row.VsBlank = "";
                row.VsStd = "";
                row.PrevData = "";

                // 現在の行にデータがなければスキップ
                if (!double.TryParse(row.VolumeResistivity, out double currentVal)) continue;

                // --- ① 対ブランク残率 (%) = (現在値 / ブランク値) * 100 ---
                if (blankVal.HasValue && blankVal.Value > 0)
                {
                    double r = (currentVal / blankVal.Value) * 100.0;
                    row.VsBlank = r.ToString("F1"); // 小数点1桁
                }

                // --- ② 対STD残率 (%) = (現在値 / STD値) * 100 ---
                if (stdVal.HasValue && stdVal.Value > 0)
                {
                    double r = (currentVal / stdVal.Value) * 100.0;
                    row.VsStd = r.ToString("F1");
                }

                // --- ③ 対前データ残率 (%) = (現在値 / ひとつ上の行の値) * 100 ---
                if (i > 0)
                {
                    // ひとつ上の行 (i-1) の値を取得
                    // ※上の行がブランクやSTDであっても、物理的に上の行と比較するのが通例です
                    var prevRow = _measureResults[i - 1];
                    if (double.TryParse(prevRow.VolumeResistivity, out double prevVal) && prevVal > 0)
                    {
                        double r = (currentVal / prevVal) * 100.0;
                        row.PrevData = r.ToString("F1");
                    }
                }
            }
        }
        // ■ メイン画面でブランク/STDが変更されたときの処理
        private void BlankStd_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_currentCondition == null) return;

            // ★修正: ?. と ?? を使って安全に文字列化する
            // 意味: SelectedItem が null なら、bVal には "-" を入れる
            string bVal = BlankCombo.SelectedItem?.ToString() ?? "-";
            _currentCondition.Blank = (bVal == "-") ? 0 : int.Parse(bVal);

            string sVal = StdCombo.SelectedItem?.ToString() ?? "-";
            _currentCondition.Std = (sVal == "-") ? 0 : int.Parse(sVal);

            // グラフ再描画
            UpdateCharts();
        }
        //画面クローズ処理の関数
        private bool ConfirmExit()
        {
            /// <summary>
            /// 終了確認ダイアログを出し、OKなら true を返す（共通で呼ぶのはこの関数）
            /// </summary>
            /// 
            var result = System.Windows.MessageBox.Show(
                "終了します。よろしいですか？",
                "確認",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);

            _exitConfirmed = (result == MessageBoxResult.OK);
            return _exitConfirmed;
        }

        // ■ グラフ更新処理 
        private void UpdateCharts()
        {
            if (_currentCondition == null) return;

            // === 1. 体積抵抗値グラフ (VrPlot) の更新 ===
            if (VrPlot.Model != null)
            {
                var model = VrPlot.Model;

                // シリーズの取得（線、OK点、NG点）
                // Tagプロパティを使って識別します
                var lineSeries = model.Series.OfType<LineSeries>().FirstOrDefault();
                var scatterOk = model.Series.OfType<ScatterSeries>().FirstOrDefault(s => s.Tag as string == "OK");
                var scatterNg = model.Series.OfType<ScatterSeries>().FirstOrDefault(s => s.Tag as string == "NG");

                // なければ作成
                if (lineSeries == null)
                {
                    lineSeries = new LineSeries { StrokeThickness = 1 };
                    model.Series.Add(lineSeries);
                }
                // 線色を現在の設定に更新
                lineSeries.Color = OxyColor.FromRgb(_vrLine.R, _vrLine.G, _vrLine.B);

                if (scatterOk == null)
                {
                    scatterOk = new ScatterSeries { Tag = "OK", MarkerType = MarkerType.Circle, MarkerSize = 4, MarkerStroke = OxyColors.Black, MarkerStrokeThickness = 1 };
                    model.Series.Add(scatterOk);
                }
                // OK点の色（通常色）
                scatterOk.MarkerFill = OxyColor.FromRgb(_vrLine.R, _vrLine.G, _vrLine.B);

                if (scatterNg == null)
                {
                    scatterNg = new ScatterSeries { Tag = "NG", MarkerType = MarkerType.Circle, MarkerSize = 4, MarkerStroke = OxyColors.Black, MarkerStrokeThickness = 1 };
                    model.Series.Add(scatterNg);
                }
                // NG点の色（赤）
                scatterNg.MarkerFill = OxyColors.Red;

                // データクリア
                lineSeries.Points.Clear();
                scatterOk.Points.Clear();
                scatterNg.Points.Clear();

                int plotIndex = 0; // X軸のインデックス

                for (int i = 0; i < _measureResults.Count; i++)
                {
                    var row = _measureResults[i];

                    // 除外ロジック
                    if (string.IsNullOrEmpty(row.Lot)) continue;
                    if ((i + 1) == _currentCondition.Blank || (i + 1) == _currentCondition.Std) continue;
                    if (string.IsNullOrEmpty(row.VolumeResistivity)) continue;

                    if (double.TryParse(row.VolumeResistivity, out double val))
                    {
                        // 線に追加
                        lineSeries.Points.Add(new DataPoint(plotIndex, val));

                        // 判定によって追加するシリーズを変える
                        if (row.Judge == "NG")
                        {
                            scatterNg.Points.Add(new ScatterPoint(plotIndex, val));
                        }
                        else
                        {
                            scatterOk.Points.Add(new ScatterPoint(plotIndex, val));
                        }

                        plotIndex++;
                    }
                }
                model.InvalidatePlot(true);
            }

            // === 2. 抵抗残率グラフ (RrPlot) の更新 ===
            if (RrPlot.Model != null)
            {
                var model = RrPlot.Model;
                var lineSeries = model.Series.OfType<LineSeries>().FirstOrDefault();
                var scatterSeries = model.Series.OfType<ScatterSeries>().FirstOrDefault();

                if (lineSeries == null)
                {
                    lineSeries = new LineSeries { StrokeThickness = 1 };
                    model.Series.Add(lineSeries);
                }
                lineSeries.Color = OxyColor.FromRgb(_rrLine.R, _rrLine.G, _rrLine.B);

                if (scatterSeries == null)
                {
                    scatterSeries = new ScatterSeries { MarkerType = MarkerType.Circle, MarkerSize = 4, MarkerStroke = OxyColors.Black, MarkerStrokeThickness = 1 };
                    model.Series.Add(scatterSeries);
                }
                scatterSeries.MarkerFill = OxyColor.FromRgb(_rrLine.R, _rrLine.G, _rrLine.B);

                lineSeries.Points.Clear();
                scatterSeries.Points.Clear();

                int plotIndex = 0;

                for (int i = 0; i < _measureResults.Count; i++)
                {
                    var row = _measureResults[i];

                    if (string.IsNullOrEmpty(row.Lot)) continue;
                    if ((i + 1) == _currentCondition.Blank || (i + 1) == _currentCondition.Std) continue;
                    if (string.IsNullOrEmpty(row.VsBlank)) continue;

                    if (double.TryParse(row.VsBlank, out double val))
                    {
                        lineSeries.Points.Add(new DataPoint(plotIndex, val));
                        scatterSeries.Points.Add(new ScatterPoint(plotIndex, val));
                        plotIndex++;
                    }
                }
                model.InvalidatePlot(true);
            }
        }

        // ボタンの有効/無効を切り替えるメソッド
        private void UpdateGraphButtonState(bool isEnabled)
        {
            if (BtnVrPrev == null) return; // 初期化前対策

            BtnVrPrev.IsEnabled = isEnabled;
            BtnVrNext.IsEnabled = isEnabled;
            BtnVrPrint.IsEnabled = isEnabled;

            BtnRrPrev.IsEnabled = isEnabled;
            BtnRrNext.IsEnabled = isEnabled;
            BtnRrPrint.IsEnabled = isEnabled;

            // スケール変更は常に有効なので変更しない
        }

        // ■ ファイル保存 (Excel版：新レイアウト対応)
        private void SaveProject(string savePath)
        {
            try
            {
                // 1. ひな型ファイルがあるか確認
                if (!File.Exists(TemplatePath))
                {
                    System.Windows.MessageBox.Show($"ひな型ファイルが見つかりません。\n{TemplatePath}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // 2. ひな型を開いて、データを書き込む
                // ひな型を直接開かず、コピーしてから開くのが安全ですが、
                // ClosedXMLは SaveAs で別名保存すれば元ファイルは変更されません。
                using (var wb = new XLWorkbook(TemplatePath))
                {
                    // ★修正: 1枚目のシートを取得
                    var ws = wb.Worksheet(1);
                    var cond = _currentCondition;

                    if (cond != null)
                    {
                        // --- (1) 左側：条件設定の書き込み (C列) ---
                        // 6行目: ファイル名 (保存するファイル名を入れておきます)
                        ws.Cell("C6").Value = System.IO.Path.GetFileName(savePath);

                        // 7行目: 測定日
                        ws.Cell("C7").Value = cond.MeasureDate;

                        // 8行目: 会社名 ～ 11行目: ELECTRODE
                        ws.Cell("C8").Value = cond.Company;
                        ws.Cell("C9").Value = cond.Product;
                        ws.Cell("C10").Value = cond.Person;
                        ws.Cell("C11").Value = cond.Electrode;

                        // 12行目: 判定値 (仮数と指数を合体させて表示)
                        // 例: 1.0E+13
                        ws.Cell("C12").Value = $"{cond.JudgeMantissa:0.000}E+{cond.JudgeExponent}";

                        // 13行目: 恒温槽温度
                        ws.Cell("C13").Value = cond.ConstantTempC;

                        // 14行目: シート枚数
                        ws.Cell("C14").Value = cond.SheetCount;

                        // 15行目: ブランク品No, 16行目: STD品No
                        ws.Cell("C15").Value = cond.Blank;
                        ws.Cell("C16").Value = cond.Std;

                        // 17行目: 印可電圧, 18行目: チャージ電圧 (設定値があれば)
                        // ※現在のConditionクラスに電圧設定がない場合は、固定値や空欄にします
                        // ws.Cell("C17").Value = ...; 

                        // ★単位に合わせて、データ表のヘッダー(G5)を書き換える
                        // 例: "シート厚(mm)" または "シート厚(cm)"
                        ws.Cell("G5").Value = $"シート厚({cond.UnitLabel})";
                    }

                    // --- (2) 右側：測定データの書き込み (F列～M列) ---
                    // データは6行目から開始
                    int startRow = 6;

                    for (int i = 0; i < _measureResults.Count; i++)
                    {
                        // 10行を超えたら書き込まない（枠外になるため）
                        if (i >= 10) break;

                        var row = ws.Row(startRow + i);
                        var data = _measureResults[i];

                        // F列(6): ロット番号
                        row.Cell(6).Value = data.Lot;

                        // G列(7): シート厚
                        // 2枚あるときは "0.050/0.048" のように書くか、1枚目だけ書くか
                        // ここでは画面の表示(SampleName)をそのまま書きます
                        row.Cell(7).Value = data.SampleName;

                        // H列(8): 測定値 (文字列のまま)
                        row.Cell(8).Value = data.MeasuredOhm;

                        // I列(9): 体積抵抗値
                        row.Cell(9).Value = data.VolumeResistivity;

                        // J列(10): 対ブランク ～ L列(12): 対STD
                        row.Cell(10).Value = data.VsBlank;
                        row.Cell(11).Value = data.PrevData;
                        row.Cell(12).Value = data.VsStd;

                        // M列(13): 試験条件/コメント
                        row.Cell(13).Value = data.Memo;
                    }

                    // 3. 別名で保存
                    wb.SaveAs(savePath);
                }

                System.Windows.MessageBox.Show("Excelファイルとして保存しました。", "完了", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"保存に失敗しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ★ここに追加：画面のヘッダー情報を更新する共通メソッド
        private void UpdateHeaderDisplay(ConditionsDialog.ConditionsResult r)
        {
            // 左ペインへの反映
            Txt_MeasDate.Text = r.MeasureDate.ToString("yyyy/MM/dd");
            Txt_Company.Text = r.Company;
            Txt_Product.Text = r.Product;
            Txt_Person.Text = r.Person;
            Txt_Electrode.Text = r.Electrode;
            Txt_JudgeValue.Text = $"{r.JudgeMantissa:0.000} E+{r.JudgeExponent}";
            Txt_ChambTemp.Text = r.ConstantTempC?.ToString() ?? "";

            // ★数値(0～10) を 文字列("-"～"10") に変換して選択させる
            BlankCombo.SelectedItem = (r.Blank == 0) ? "-" : r.Blank.ToString();
            StdCombo.SelectedItem = (r.Std == 0) ? "-" : r.Std.ToString();

            // 単位によるヘッダー変更
            // ※ColSheetThicknessという名前がまだXAMLに付いていない場合はエラーになるので
            //   一旦コメントアウトするか、下のステップ3で名前を付けてください
            // if (ColSheetThickness != null)
            // {
            //    ColSheetThickness.Header = $"シート厚({r.UnitLabel})";
            // }
        }

        // ■ 起動時の自動接続処理
        private async void ConnectDevicesAsync()
        {
            // ★変更：タイトルバーではなくステータスバーに表示
            StatusMessage.Text = "接続状態: 接続中...";

            // 1. Excelから設定をロード
            var targetSerials = LoadDeviceSerialsFromExcel();

            if (targetSerials.Count == 0)
            {
                StatusMessage.Text = "接続状態: 設定なし(Excel未設定)";
                return;
            }

            try
            {
                // 2. 自動接続実行（画面が固まらないように裏で動く）
                string log = await _deviceMgr.AutoConnectAsync(targetSerials);

                // 3. 結果確認
                bool allConnected =
                    _deviceMgr.IsConnected(DeviceRole.Sm7110_1) &&
                    _deviceMgr.IsConnected(DeviceRole.Sm7420_1) &&
                    _deviceMgr.IsConnected(DeviceRole.Sm7110_2) &&
                    _deviceMgr.IsConnected(DeviceRole.Sm7420_2);

                if (allConnected)
                {
                    // ★変更：接続完了表示
                    StatusMessage.Text = "接続状態: 接続完了";

                    // 全台OKならメッセージは出さずに静かに開始
                }
                else
                {
                    // ★変更：不完全表示
                    StatusMessage.Text = "接続状態: 接続不完全";

                    // 失敗時は詳細ログを表示して注意喚起
                    System.Windows.MessageBox.Show("一部の装置が見つかりませんでした。\nMasterData.xlsxの設定とUSB接続を確認してください。\n\n" + log, "接続結果", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"接続処理中にエラーが発生しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);

                // ★変更：エラー表示
                StatusMessage.Text = "接続状態: エラー発生";
            }
        }

        // MasterData.xlsx からシリアル番号設定を読み込む
        private Dictionary<DeviceRole, string> LoadDeviceSerialsFromExcel()
        {
            var dict = new Dictionary<DeviceRole, string>();
            string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MasterData.xlsx");

            if (!File.Exists(path)) return dict;

            try
            {
                // FileShare.ReadWrite を指定して開くことで、他（ConditionsDialogなど）が開いていても読み込めるようにする
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var wb = new XLWorkbook(fs))
                {
                    if (wb.Worksheets.TryGetWorksheet("Devices", out var ws))
                    {
                        // 2行目からデータ読み込み（1行目はヘッダー想定）
                        int row = 2;
                        while (!ws.Cell(row, 1).IsEmpty())
                        {
                            string roleStr = ws.Cell(row, 1).GetString().Trim(); // A列: Role名
                            string serial = ws.Cell(row, 2).GetString().Trim();  // B列: シリアル

                            // 文字列をEnumに変換 ("Sm7110_1" -> DeviceRole.Sm7110_1)
                            if (Enum.TryParse(roleStr, true, out DeviceRole role))
                            {
                                if (!dict.ContainsKey(role))
                                {
                                    dict.Add(role, serial);
                                }
                            }
                            row++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"MasterData.xlsxの読み込みに失敗しました。\n{ex.Message}", "設定エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return dict;
        }

        // ■ グラフ操作ボタンの実装

        // 共通：選択行を移動させるヘルパーメソッド
        private void MoveGridSelection(int direction)
        {
            if (MainDataGrid.Items.Count == 0) return;

            int newIndex = MainDataGrid.SelectedIndex + direction;

            // 範囲チェック (0 ～ データの個数-1)
            if (newIndex < 0) newIndex = 0;
            if (newIndex >= MainDataGrid.Items.Count) newIndex = MainDataGrid.Items.Count - 1;

            // 選択を変更してスクロール
            MainDataGrid.SelectedIndex = newIndex;
            MainDataGrid.ScrollIntoView(MainDataGrid.Items[newIndex]);
        }

        // 共通：グラフを印刷するヘルパーメソッド
        private void PrintGraph(FrameworkElement graphElement, string jobTitle)
        {
            var printDlg = new System.Windows.Controls.PrintDialog();
            if (printDlg.ShowDialog() == true)
            {
                // 印刷実行
                printDlg.PrintVisual(graphElement, jobTitle);
            }
        }

        #endregion
        // ---------------------------------------------------------共通関数ここまで



        // 体積抵抗値(Volume Resister_Vr)グラフの設定関数
        #region

        //グラフの設定
        private PlotModel CreateVrPlotModel()
        {
            var model = new PlotModel
            {
                PlotAreaBorderColor = OxyColor.FromRgb(0, 0, 160),
                PlotAreaBorderThickness = new OxyThickness(2)
            };

            var yAxis = new LogarithmicAxis
            {
                Position = AxisPosition.Left,// 軸の表示位置：左側
                Title = "(Ω·cm)",// 軸タイトルの文字列
                Base = 10,// 対数の底：10（10進対数
                Minimum = 1e10,// 表示範囲の下端（10^10） これで1e9から表示される
                Maximum = 1e17,// 表示範囲の上端（10^17） これで1e16まで表示される
                IsZoomEnabled = false,// マウスホイール等でのズームを禁止
                IsPanEnabled = false,// ドラッグによるパン（平行移動）を禁止
                MajorStep = 1,// 主目盛の間隔：1デケードごと（…10^10,10^11,…）
                MinorStep = 1,// ※LogarithmicAxis では通常効果なし（小目盛は2～9倍が自動）
                MajorGridlineStyle = LineStyle.Solid,// 主グリッド線を実線で表示
                MajorGridlineThickness = 1,// 主グリッド線の太さ
                MajorGridlineColor = OxyColor.FromRgb(0, 0, 160),// 主グリッド線の色（濃い青）
                MinorGridlineStyle = LineStyle.None,// 補助グリッド線（2～9倍の細線）は表示しない
                AxislineStyle = LineStyle.None, // 軸本体の線（縦の軸線）を非表示
                MajorTickSize = 0,// 主目盛の“ヒゲ”を非表示（長さ0）
                MinorTickSize = 0// 補助目盛の“ヒゲ”も非表示（長さ0）
            };

            yAxis.LabelFormatter = v =>
            {
                var n = (int)Math.Round(Math.Log10(v));
                return $"10E+{n - 1}";
            };

            model.Axes.Add(yAxis);

            var xAxis = new LinearAxis
            {
                Position = AxisPosition.Bottom,
                Title = "No.",
                IsZoomEnabled = false,
                IsPanEnabled = false,
                MajorGridlineStyle = LineStyle.None,
                MinorGridlineStyle = LineStyle.None,
                MajorTickSize = 0,// 主目盛の“ヒゲ”を非表示（長さ0）
                MinorTickSize = 0// 補助目盛の“ヒゲ”も非表示（長さ0）
            };
            model.Axes.Add(xAxis);

            var series = new LineSeries { MarkerType = MarkerType.Circle };
            model.Series.Add(series);

            return model;
        }

        // 抵抗残率(Resistance Remaining rate_Rr)グラフの設定関数（初期 0～200%）
        
        private PlotModel CreateRrPlotModel()
        {
            var model = new PlotModel
            {
                PlotAreaBorderColor = OxyColor.FromRgb(0, 128, 0),   // 緑枠（任意）
                PlotAreaBorderThickness = new OxyThickness(2)
            };

            // X軸
            var x = new LinearAxis
            {
                Position = AxisPosition.Bottom,
                Title = "No.",
                IsZoomEnabled = false,
                IsPanEnabled = false,
                MajorGridlineStyle = LineStyle.None,
                MinorGridlineStyle = LineStyle.None
            };
            model.Axes.Add(x);

            // ★ Y軸（保持用にフィールドへ代入）
            _rrYAxis = new LinearAxis
            {
                Position = AxisPosition.Left,
                Title = "(%)",
                Minimum = 0,                 // 初期下限
                Maximum = 200,               // 初期上限
                IsZoomEnabled = false,       // ズーム禁止
                IsPanEnabled = false,        // パン禁止
                MajorStep = 20,              // 20%刻み
                MinorGridlineStyle = LineStyle.None,
                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineThickness = 1,
                MajorGridlineColor = OxyColor.FromRgb(0, 160, 0),
                AxislineStyle = LineStyle.None,
                MajorTickSize = 0,
                MinorTickSize = 0
                // LabelFormatter = _ => string.Empty, // 目盛ラベルを消したいなら有効化
            };
            model.Axes.Add(_rrYAxis);

            // ダミーシリーズ（必要に応じて差し替え）
            model.Series.Add(new LineSeries { MarkerType = MarkerType.None });

            return model;
        }

        // ★ 追加：RrPlot のスケールを適用するヘルパ
        private void ApplyRrScale(double min, double max)
        {
            if (_rrYAxis == null || RrPlot?.Model == null) return;
            _rrYAxis.Minimum = min;
            _rrYAxis.Maximum = max;
            RrPlot.InvalidatePlot(true);  // 再描画
        }

        private void ApplyChartColors()
        {
            // 体積抵抗グラフ
            if (VrPlot?.Model is PlotModel vrm)
            {
                vrm.PlotAreaBackground = OxyColor.FromRgb(_vrBg.R, _vrBg.G, _vrBg.B);
                foreach (var ax in vrm.Axes)
                {
                    ax.MajorGridlineColor = OxyColor.FromRgb(_vrGrid.R, _vrGrid.G, _vrGrid.B);
                }
                foreach (var s in vrm.Series)
                {
                    if (s is LineSeries ls) ls.Color = OxyColor.FromRgb(_vrLine.R, _vrLine.G, _vrLine.B);
                }
                VrPlot.InvalidatePlot(true);
            }

            // 抵抗残率グラフ
            if (RrPlot?.Model is PlotModel rrm)
            {
                rrm.PlotAreaBackground = OxyColor.FromRgb(_rrBg.R, _rrBg.G, _rrBg.B);
                foreach (var ax in rrm.Axes)
                {
                    ax.MajorGridlineColor = OxyColor.FromRgb(_rrGrid.R, _rrGrid.G, _rrGrid.B);
                }
                foreach (var s in rrm.Series)
                {
                    if (s is LineSeries ls) ls.Color = OxyColor.FromRgb(_rrLine.R, _rrLine.G, _rrLine.B);
                }
                RrPlot.InvalidatePlot(true);
            }
        }

        // × クリックを含むすべてのクローズ経路で呼ばれる
        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            // まだメニュー側で確認済みでなければ、ここで確認する
            if (!_exitConfirmed)
            {
                if (!ConfirmExit())
                {
                    e.Cancel = true; // キャンセル
                    return;
                }
            }

            // 通信ポートを閉じる
            _deviceMgr.Dispose();
            // ここに来たら終了確定
        }
        #endregion

        //メイン画面内のボタンのイベントハンドラ
        #region

        // 条件設定ボタンが押されたとき
        private void CondSet_Click(object sender, RoutedEventArgs e)
        {
            // 1.現在値を渡してダイアログを開く（null/空はそのままでOK）
            // 今入力されている会社名などを初期値として渡します
            var dlg = new ConditionsDialog(
                initialCompany: Txt_Company.Text,
                initialProduct: Txt_Product.Text,
                initialPerson: Txt_Person.Text
            )
            {
                Owner = this // この画面の子画面として開く設定
            };

            // 2. ダイアログを表示して、ユーザーが「OK」を押すのを待つ
            // ShowDialog() が true を返したら「OKが押された」という意味です
            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                // 3. ダイアログから結果データを受け取る
                var r = dlg.Result;
                _currentCondition = r;  // 計算用に全体の設定を保存しておく

                // --- 画面左側（テキストボックス）へ書き写す ---
                Txt_MeasDate.Text = r.MeasureDate.ToString("yyyy/MM/dd"); // 日付
                Txt_Company.Text = r.Company; // 会社名
                Txt_Product.Text = r.Product; // 製品名
                Txt_Person.Text = r.Person;  // 担当者名
                Txt_Electrode.Text = r.Electrode;          // 電極"φ50" / "φ70" / "φ100"

                // 判定値（例: "1.000 E+13"）
                Txt_JudgeValue.Text = $"{r.JudgeMantissa:0.000} E+{r.JudgeExponent}";
                // 恒温槽温度（nullの場合は空文字にする）
                Txt_ChambTemp.Text = r.ConstantTempC?.ToString() ?? "";

                // コンボボックスの選択も復元
                BlankCombo.SelectedItem = r.Blank;
                StdCombo.SelectedItem = r.Std;

                //シート枚数が2枚かどうか判定
                bool isTwoSheets = (r.SheetCount == 2);

                //単位に合わせて表のヘッダーを書き換える
                // r.UnitLabel には "mm" または "cm" が入っています
                if (ColSheetThickness != null)
                {
                    ColSheetThickness.Header = $"シート厚({r.UnitLabel})";
                }


                // --- ★ここが重要：画面中央の表（DataGrid）へ書き写す ---
                // ダイアログで入力された10行分のデータを、メイン画面のリストにコピーします
                if (r.Lots != null)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        // ダイアログ側の行数が足りなければ終了
                        if (i >= r.Lots.Count) break;

                        var srcRow = r.Lots[i];       // コピー元（ダイアログのデータ）
                        var destRow = _measureResults[i]; // コピー先（メイン画面のデータ）

                        // ロット番号をコピー
                        // ?? "" は「もしnull（空っぽ）なら空文字を入れてね」という意味
                        destRow.Lot = srcRow.Lot ?? "";

                        //行ごとに「2枚目を表示するか」を設定
                        destRow.IsSheet2Visible = isTwoSheets;

                        // シート厚を数値としてコピー
                        // これを入れると、MeasureResultDataの中で自動的に
                        // SampleName（"0.050/..."）も更新されます！
                        destRow.Thickness1 = r.Lots[i].Thickness1 ?? 0;
                        destRow.Thickness2 = r.Lots[i].Thickness2 ?? 0; // 2枚目が無い場合は0になりますが、非表示になるのでOK

                        // 測定結果などはまだないのでクリア（空に）しておく
                        destRow.MeasuredOhm = "";
                        destRow.VolumeResistivity = "";
                        destRow.Judge = "";
                    }
                }

                
            }

            SetCenterMessage("測定待機中。開始ボタンを押してください。");
        }

        private void RefResist_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new RefResistDialog { Owner = this };
            dlg.ShowDialog();   // 必要なら結果を拾うように拡張可
        }

        // ■ 開始ボタン (Start_Click)
        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            // 測定条件のチェック
            if (_measureResults.Count == 0 || _currentCondition == null)
            {
                System.Windows.MessageBox.Show("測定条件が設定されていません。\n先に「新規測定」または「条件設定」を行ってください。", "確認", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 二重起動防止
            if (_cancellationTokenSource != null) return;

            // 中断用トークンの生成
            _cancellationTokenSource = new System.Threading.CancellationTokenSource();
            var token = _cancellationTokenSource.Token;

            // UIロック（ボタン無効化など）
            condSet_btn.IsEnabled = false;
            StatusMessage.Text = "状態: 測定開始...";

            //開始メッセージ
            SetCenterMessage("測定を開始します...", isActive: true);

            try
            {
                // === 1. 測定器の初期化設定 ===
                StatusMessage.Text = "状態: 測定器初期化中...";

                // 実機がつながっているか確認
                bool isSimulate = !_deviceMgr.IsConnected(DeviceRole.Sm7110_1);

                if (!isSimulate)
                {
                    // 実機へのコマンド送信例（Measure.cppの初期化フロー）
                    // 電圧設定
                    _deviceMgr.SendCommand(DeviceRole.Sm7110_1, $":VOLTage {_settingVoltage}");
                    // レンジ設定など...
                    await Task.Delay(500); // 通信ウェイト
                }
                else
                {
                    // シミュレーション時は少しウェイトを入れるだけ
                    await Task.Delay(500);
                }

                // === 2. 測定ループ (Lot 1 ～ 10) ===
                for (int i = 0; i < _measureResults.Count; i++)
                {
                    var row = _measureResults[i];

                    // ロット番号が空ならスキップ
                    if (string.IsNullOrEmpty(row.Lot)) continue;

                    // DataGridの選択行を移動（今どこを測っているか分かりやすくする）
                    MainDataGrid.SelectedIndex = i;
                    MainDataGrid.ScrollIntoView(row);

                    // --- 1枚目の測定 ---
                    await MeasureOneSampleAsync(row, isSheet2: false, isSimulate, token);

                    // 中断チェック
                    if (token.IsCancellationRequested) throw new TaskCanceledException();

                    // --- 2枚目の測定 (設定されている場合) ---
                    if (_currentCondition.SheetCount == 2)
                    {
                        await MeasureOneSampleAsync(row, isSheet2: true, isSimulate, token);
                    }

                    // 中断チェック
                    if (token.IsCancellationRequested) throw new TaskCanceledException();
                }

                StatusMessage.Text = "状態: 測定完了";
                SetCenterMessage("全ロットの測定が完了しました。");
                System.Windows.MessageBox.Show("全ロットの測定が完了しました。", "完了", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (TaskCanceledException)
            {
                StatusMessage.Text = "状態: 測定中断";
                SetCenterMessage("測定が中断されました。", isError: true);
                System.Windows.MessageBox.Show("測定を中断しました。", "中断", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                StatusMessage.Text = "状態: エラー発生";
                SetCenterMessage($"エラーが発生しました: {ex.Message}", isError: true);
                System.Windows.MessageBox.Show($"測定中にエラーが発生しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                // 後始末
                _cancellationTokenSource.Dispose();
                _cancellationTokenSource = null;
                condSet_btn.IsEnabled = true;

                // 終了時の除電処理など（実機の場合）
                if (!_deviceMgr.IsConnected(DeviceRole.Sm7110_1))
                {
                    // _deviceMgr.SendCommand(DeviceRole.Sm7110_1, ":STOP"); // 必要なら
                }

                // データがあるのでボタンを有効化
                if (_measureResults.Count > 0)
                {
                    UpdateGraphButtonState(true);
                }
            }
        }

        // 1回分の測定処理（チャージ待ち → 測定 → 計算）
        private async Task MeasureOneSampleAsync(MeasureResultData row, bool isSheet2, bool isSimulate, System.Threading.CancellationToken token)
        {
            // シート厚の取得 (0ならスキップ)
            double thickness = isSheet2 ? row.Thickness2 : row.Thickness1;
            if (thickness <= 0) return;

            // 1. チャージ（電圧印加待ち）
            for (int t = 0; t < _settingChargeSec; t++)
            {

                // ★追加：バナー更新（残り時間を表示）
                string status = $"No.{row.No} ({(isSheet2 ? "2枚目" : "1枚目")}) チャージ中... 残り {_settingChargeSec - t}秒";
                SetCenterMessage(status, isActive: true);

                StatusMessage.Text = $"状態: No.{row.No} ({(isSheet2 ? "2枚目" : "1枚目")}) チャージ中... 残り {_settingChargeSec - t}秒";
                await Task.Delay(1000, token); // 1秒待機
            }

            // 2. 測定実行
            string measStatus = $"No.{row.No} ({(isSheet2 ? "2枚目" : "1枚目")}) 測定中...";
            SetCenterMessage(measStatus, isActive: true);
            StatusMessage.Text = $"状態: No.{row.No} 測定中...";
            double measuredValue = 0;

            if (isSimulate)
            {
                // ★シミュレーション：ランダムな抵抗値を生成 (1.0E+12 ～ 9.0E+13 の間)
                var rand = new Random();
                measuredValue = rand.NextDouble() * 9.0e13 + 1.0e12;
                await Task.Delay(500, token); // 測定器の応答待ち演出
            }
            else
            {
                // ★実機：コマンド送信して値を取得
                // DeviceRole は本来はチャンネルごとに切り替える必要がありますが、
                // ここでは仮に Sm7110_1 を使用します。
                // 実際は row.No に応じて切り替えるロジックを入れます。

                string res = await Task.Run(() => _deviceMgr.Query(DeviceRole.Sm7110_1, ":MEASure?"));
                // 応答例: "2.3456E+12"
                if (double.TryParse(res, out double val))
                {
                    measuredValue = val;
                }
            }

            // 3. データ格納 & 計算
            // 測定値を文字列でセット ("G3"などで有効桁数を調整)
            row.MeasuredOhm = measuredValue.ToString("0.00E+00");

            // 体積抵抗率の計算 (旧C++ロジック使用)
            string electrode = _currentCondition?.Electrode ?? "φ50";
            double rho = MeasureLogic.CalculateVolumeResistivity(measuredValue, thickness, electrode);
            row.VolumeResistivity = rho.ToString("0.00E+00");

            // 判定
            // 判定基準値: (仮数 * 10^指数)
            if (_currentCondition != null)
            {
                double criteria = _currentCondition.JudgeMantissa * Math.Pow(10, _currentCondition.JudgeExponent);
                row.Judge = MeasureLogic.Judge(rho, criteria);
            }

            // 判定
            if (_currentCondition != null)
            {
                double criteria = _currentCondition.JudgeMantissa * Math.Pow(10, _currentCondition.JudgeExponent);
                row.Judge = MeasureLogic.Judge(rho, criteria);
            }

            // ★追加：残率（%）を一括再計算
            CalculateRatios();

            // グラフ更新
            UpdateCharts(); 
        }

        // ■ 終了（中断）ボタン (End_Click)
        private void End_Click(object sender, RoutedEventArgs e)
        {
            if (_cancellationTokenSource != null)
            {
                if (System.Windows.MessageBox.Show("測定を中断しますか？", "確認", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _cancellationTokenSource.Cancel(); // キャンセル通知を送る
                }
            }
        }

        private void VrBefLot_Click(object sender, RoutedEventArgs e) 
        {
            MoveGridSelection(-1); // 前へ
        }
        private void VrNextLot_Click(object sender, RoutedEventArgs e) 
        {
            MoveGridSelection(1);  // 次へ
        }
        private void VrPrint_Click(object sender, RoutedEventArgs e) 
        {
            // グラフコントロール(VrPlot)を印刷
            PrintGraph(VrPlot, "体積抵抗値グラフ印刷");
        }

        private void RrBefLot_Click(object sender, RoutedEventArgs e) 
        {
            MoveGridSelection(-1); // 前へ
        }
        private void RrNextLot_Click(object sender, RoutedEventArgs e) 
        {
            MoveGridSelection(1);  // 次へ
        }

        // 「スケール変更」ボタン
        private void RrChartScale_Click(object sender, RoutedEventArgs e)
        {
            double curMin = _rrYAxis?.ActualMinimum ?? 0;
            double curMax = _rrYAxis?.ActualMaximum ?? 200;

            var dlg = new ScaleDialog(curMin, curMax) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                ApplyRrScale(dlg.MinValue, dlg.MaxValue);
            }
        }

        private void RrPrint_Click(object sender, RoutedEventArgs e) 
        {
            // グラフコントロール(RrPlot)を印刷
            PrintGraph(RrPlot, "抵抗残率グラフ印刷");
        }

        #endregion


        //メニューバーのイベントハンドラ
        #region
        private void NewFile_Click(object sender, RoutedEventArgs e)
        {
            condSet_btn.IsEnabled = true;
            UpdateGraphButtonState(false);
            SetCenterMessage("測定条件を設定するか、既存の測定データファイルを選択してください。");
        }

        // ■ ファイル読み込み (Excel版：新レイアウト対応)
        private void OpenFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "測定データ (*.xlsx)|*.xlsx",
                Title = "測定データを開く"
            };

            if (dlg.ShowDialog() == true)
            {
                try
                {
                    // 読み込み中はファイルがロックされるので注意
                    using (var wb = new XLWorkbook(dlg.FileName))
                    {
                        // ★修正: 1枚目のシートを取得
                        var ws = wb.Worksheet(1);

                        var r = new ConditionsDialog.ConditionsResult();

                        // --- (1) 左側：条件設定の読み込み ---
                        // エラー回避のため、セルが空でないか確認しながら取得するヘルパー的な書き方

                        // C7: 測定日
                        if (!ws.Cell("C7").IsEmpty())
                            r.MeasureDate = ws.Cell("C7").GetDateTime();
                        else
                            r.MeasureDate = DateTime.Now;

                        r.Company = ws.Cell("C8").GetString();
                        r.Product = ws.Cell("C9").GetString();
                        r.Person = ws.Cell("C10").GetString();
                        r.Electrode = ws.Cell("C11").GetString();

                        // C12: 判定値 ("1.0E+13" 形式の文字列を分解する)
                        string judgeValStr = ws.Cell("C12").GetString(); // "1.000E+13"
                        if (!string.IsNullOrEmpty(judgeValStr) && judgeValStr.Contains("E+"))
                        {
                            var parts = judgeValStr.Split(new[] { "E+" }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length == 2)
                            {
                                double.TryParse(parts[0], out double mantissa);
                                int.TryParse(parts[1], out int exponent);
                                r.JudgeMantissa = mantissa;
                                r.JudgeExponent = exponent;
                            }
                        }
                        else
                        {
                            // 読み取れなかった場合のデフォルト
                            r.JudgeMantissa = 1.0;
                            r.JudgeExponent = 9;
                        }

                        // C13: 温度
                        if (!ws.Cell("C13").IsEmpty())
                            r.ConstantTempC = (int)ws.Cell("C13").GetDouble();

                        // C14: シート枚数
                        if (!ws.Cell("C14").IsEmpty())
                            r.SheetCount = (int)ws.Cell("C14").GetDouble();
                        else
                            r.SheetCount = 1; // デフォルト

                        // C15, C16: No
                        if (!ws.Cell("C15").IsEmpty()) r.Blank = (int)ws.Cell("C15").GetDouble();
                        if (!ws.Cell("C16").IsEmpty()) r.Std = (int)ws.Cell("C16").GetDouble();

                        // ★単位の判定 (G5セルのヘッダー文字から "cm" か "mm" を推測)
                        string headerText = ws.Cell("G5").GetString(); // "シート厚(cm)"
                        if (headerText.Contains("cm"))
                            r.UnitLabel = "cm";
                        else
                            r.UnitLabel = "mm";

                        _currentCondition = r; // 保持

                        // --- (2) 画面のヘッダー表示を更新 ---
                        UpdateHeaderDisplay(r);

                        // --- (3) 右側：測定データの読み込み ---
                        _measureResults.Clear();

                        // 6行目から10行分
                        for (int i = 0; i < 10; i++)
                        {
                            var row = ws.Row(6 + i);
                            var newData = new MeasureResultData();

                            // No.は行番号から自動生成 (01, 02...)
                            newData.No = (i + 1).ToString("00");

                            // F列(6): ロット番号
                            newData.Lot = row.Cell(6).GetString();

                            // G列(7): シート厚 (文字列として読み込んで表示)
                            // ※注意: 計算用の数値(Thickness1)への逆変換は、
                            // スラッシュ区切りかどうかで簡易的に判定して復元します
                            string thickStr = row.Cell(7).GetString();
                            newData.SampleName = thickStr; // 表示用

                            if (thickStr.Contains("/"))
                            {
                                // "0.050/0.048" の場合
                                var thParts = thickStr.Split('/');
                                if (thParts.Length >= 1) double.TryParse(thParts[0], out double t1);
                                if (thParts.Length >= 2) double.TryParse(thParts[1], out double t2);
                                // ここでプロパティにセットすると SampleName が上書き再生成されるがOK
                                newData.Thickness1 = double.Parse(thParts[0]);
                                newData.Thickness2 = double.Parse(thParts[1]);
                            }
                            else if (double.TryParse(thickStr, out double val))
                            {
                                newData.Thickness1 = val;
                                newData.Thickness2 = 0;
                            }

                            // H列～M列
                            newData.MeasuredOhm = row.Cell(8).GetString();
                            newData.VolumeResistivity = row.Cell(9).GetString();
                            newData.VsBlank = row.Cell(10).GetString();
                            newData.PrevData = row.Cell(11).GetString();
                            newData.VsStd = row.Cell(12).GetString();
                            newData.Memo = row.Cell(13).GetString();

                            // 判定は保存していなかったので、再計算するか、空にしておく
                            // (元のCSVには判定列がなかったので読み飛ばしています)
                            // もしExcelに判定列を追加したならここも読み込んでください

                            // 2枚目表示フラグの設定
                            newData.IsSheet2Visible = (r.SheetCount == 2);

                            _measureResults.Add(newData);
                        }

                        // DataGrid再バインド
                        MainDataGrid.ItemsSource = _measureResults;

                        // パス保持＆ボタン有効化
                        _currentFilePath = dlg.FileName;
                        condSet_btn.IsEnabled = true;

                        System.Windows.MessageBox.Show("読み込みが完了しました。", "完了", MessageBoxButton.OK, MessageBoxImage.Information);

                        UpdateGraphButtonState(true);
                    }
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"読み込みに失敗しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // ■ 上書き保存 (SaveFile_Click)
        private void SaveFile_Click(object sender, RoutedEventArgs e)
        {
            // まだ一度も保存されていない（パスがない）場合は「名前を付けて保存」へ流す
            if (string.IsNullOrEmpty(_currentFilePath))
            {
                SaveAsFile_Click(sender, e);
                return;
            }

            // 既存パスに上書き保存
            SaveProject(_currentFilePath);
        }

        // ■ 名前を付けて保存 (SaveAsFile_Click)
        private void SaveAsFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "測定データ (*.xlsx)|*.xlsx",
                Title = "名前を付けて保存",
                FileName = "MeasurementData.xlsx" // デフォルトファイル名
            };

            // 既に開いているファイルがあれば、そのディレクトリを初期位置にする
            if (!string.IsNullOrEmpty(_currentFilePath))
            {
                dlg.InitialDirectory = System.IO.Path.GetDirectoryName(_currentFilePath);
                dlg.FileName = System.IO.Path.GetFileName(_currentFilePath);
            }

            if (dlg.ShowDialog() == true)
            {
                // 保存処理を実行
                SaveProject(dlg.FileName);

                // 現在のファイルパスを更新
                _currentFilePath = dlg.FileName;

                // タイトルバーなどにファイル名を表示しても親切です
                this.Title = $"体積抵抗 自動計測システム - {System.IO.Path.GetFileName(_currentFilePath)}";
            }
        }

        // ■ メニューバー: 印刷 (現在の画面全体を印刷)
        private void PrintFile_Click(object sender, RoutedEventArgs e)
        {
            var printDlg = new System.Windows.Controls.PrintDialog();
            if (printDlg.ShowDialog() == true)
            {
                // 印刷用に一時的にレイアウトを調整するならここで行う
                // 今回は画面に見えている Grid 全体を印刷します

                // ※印刷範囲: メニューとステータスバーを除くメインエリア
                // MainWindow.xaml の構造上、DockPanel の中身全部だとメニューも入るため、
                // Gridの部分だけ印刷するのが綺麗です。
                // MainWindow.xaml の <Grid Margin="8"> に x:Name="MainContentGrid" をつけると良いです。
                // 名前がない場合は this (Window全体) を印刷します。

                printDlg.PrintVisual(this, $"測定データ印刷_{DateTime.Now:yyyyMMdd}");
            }
        }

        // ■ メニューバー: 日報印刷 (データ一覧のみ印刷)
        private void PrintDailyReport_Click(object sender, RoutedEventArgs e)
        {
            // 旧ソフトの日報＝その日の測定リスト一覧
            // DataGrid の中身を印刷します

            var printDlg = new System.Windows.Controls.PrintDialog();
            if (printDlg.ShowDialog() == true)
            {
                // DataGrid (MainDataGrid) だけを印刷
                if (MainDataGrid != null)
                {
                    // 印刷タイトルなどのヘッダーを付けたい場合は、
                    // 一時的に StackPanel を作って DataGrid を包むなどの工夫が必要ですが、
                    // ここではシンプルに DataGrid を印刷します。
                    printDlg.PrintVisual(MainDataGrid, $"日報印刷_{DateTime.Now:yyyyMMdd}");
                }
            }
        }

        // ■ メニューバー: 点検データ閲覧
        private void InspectionData_Click(object sender, RoutedEventArgs e)
        {
            // 先ほど作成した履歴ウィンドウを開く
            var win = new InspectionHistoryWindow();
            win.Owner = this;
            win.ShowDialog();
        }

        // メニュー「終了」
        private void CloseFile_Click(object sender, RoutedEventArgs e)
        {
            if (ConfirmExit())
            {
                // Close() -> Closing イベントが発火するが、_exitConfirmed が true なので再確認は出ない
                Close();
            }
        }

        
        // メニュー「機器アドレス設定」クリック時
        private void DeviceSet_Click(object sender, RoutedEventArgs e)
        {
            // 新しい設定画面のインスタンスを作成
            var settingWindow = new DeviceSettingWindow();

            // メイン画面の中央に表示されるようにオーナーを設定
            settingWindow.Owner = this;

            // モーダル（親画面を操作不能にする状態）で表示
            // ※Show() ではなく ShowDialog() を使うことで、閉じるまでここで処理が止まります
            settingWindow.ShowDialog();

            // 画面が閉じられた後の処理（必要であれば）
            // 例: 設定ファイルから最新のポート情報を再読み込みする、など
            // LoadSystemSettings(); 
        }

        private void MeasSet_Click(object sender, RoutedEventArgs e)
        {
            // 現在の設定値を渡してダイアログを開く
            var dlg = new MeasureSettingsDialog(
                voltageV: (int)_settingVoltage,
                chMin: _settingChargeSec / 60,
                chSec: _settingChargeSec % 60,
                retry: _settingRetry,
                avgMode: _settingAvgMode,
                avgCount: _settingAvgCount
            )
            { Owner = this };

            if (dlg.ShowDialog() == true && dlg.Result != null)
            {
                var r = dlg.Result;

                // ★結果を変数に保存
                _settingVoltage = r.VoltageV;
                _settingChargeSec = (r.ChargeMinutes * 60) + r.ChargeSeconds;
                _settingRetry = r.RetryCount;
                _settingAvgMode = r.AvgMode;
                _settingAvgCount = r.AvgCount;

                System.Windows.MessageBox.Show("測定設定を更新しました。", "設定", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }


        private void ChartSet_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ChartSettingsDialog(_vrBg, _vrGrid, _vrLine, _rrBg, _rrGrid, _rrLine) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                // 受領
                _vrBg = dlg.VrBgColor; _vrGrid = dlg.VrGridColor; _vrLine = dlg.VrLineColor;
                _rrBg = dlg.RrBgColor; _rrGrid = dlg.RrGridColor; _rrLine = dlg.RrLineColor;

                // 反映
                ApplyChartColors();

                // Excel に保存
                ChartColorStore.Save(_vrBg, _vrGrid, _vrLine, _rrBg, _rrGrid, _rrLine);

                System.Windows.MessageBox.Show(ChartColorStore.XlsxPath, "保存先パス");

            }
        }

        private void InsulateDeviceCheck_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Sm7110TestDialog { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                // 必要なら結果を回収して使う
                // int ch = dlg.SelectedChannel;
                // string last = dlg.ReceivedText;
            }
        }

        // メニュー「バージョン情報」クリック時
        private void ShowVersion_Click(object sender, RoutedEventArgs e)
        {
            var aboutWindow = new AboutWindow();
            aboutWindow.Owner = this; // メイン画面の中央に出す
            aboutWindow.ShowDialog(); // モーダル表示
        }

        #endregion

    }
}
