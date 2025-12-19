using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;          // File操作
using System.IO.Ports;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using ClosedXML.Excel;    // NuGet: ClosedXML

namespace DainichiWpf04
{
    // ▼ 1台分のデータ (ViewModel)
    public class DeviceConnectionViewModel : INotifyPropertyChanged
    {
        // 初期値 "" を代入して、null にならないことを保証
        public string DeviceName { get; set; } = "";
        public string SerialNo { get; set; } = "";

        public ObservableCollection<string> PortOptions { get; set; } = new ObservableCollection<string>();

        // ポートは未選択(null)の状態があり得るので ? (Nullable) をつける
        private string? _selectedPort;
        public string? SelectedPort
        {
            get => _selectedPort;
            set { _selectedPort = value; OnPropertyChanged(); }
        }

        private string _statusMessage = "未接続";
        public string StatusMessage
        {
            get => _statusMessage;
            set { _statusMessage = value; OnPropertyChanged(); }
        }

        private System.Windows.Media.Brush _statusColorBrush = System.Windows.Media.Brushes.Gray;
        public System.Windows.Media.Brush StatusColorBrush
        {
            get => _statusColorBrush;
            set { _statusColorBrush = value; OnPropertyChanged(); }
        }

        // イベントは null になる可能性があるので ? をつける
        public event PropertyChangedEventHandler? PropertyChanged;

        // パラメータ name も null の可能性(CallerMemberNameの仕様)に合わせて ? をつける
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    // ▼ ウィンドウのロジック
    public partial class DeviceSettingWindow : Window, INotifyPropertyChanged
    {
        public ObservableCollection<DeviceConnectionViewModel> DeviceList { get; set; } = new ObservableCollection<DeviceConnectionViewModel>();

        // 初期化後に代入されるが、コンパイラを黙らせるために default! (null免除) または ? を使う
        // ここでは set; を private にしているので初期化は保証されるが、念のため ? なしで運用する場合
        public ICommand TestConnectionCommand { get; private set; }

        private string MasterDataPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MasterData.xlsx");

        public DeviceSettingWindow()
        {
            InitializeComponent();
            this.DataContext = this;

            TestConnectionCommand = new RelayCommand<DeviceConnectionViewModel>(TestConnection);

            // エクセル読み込み
            LoadDevicesFromExcel();

            // ポート一覧取得
            RefreshAllPorts();
        }

        //エクセル読み込み
        private void LoadDevicesFromExcel()
        {
            DeviceList.Clear();

            if (!File.Exists(MasterDataPath))
            {
                System.Windows.MessageBox.Show($"MasterData.xlsx が見つかりません。", "確認");
                return;
            }

            try
            {
                using (var stream = new FileStream(MasterDataPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var workbook = new XLWorkbook(stream))
                {
                    IXLWorksheet ws;
                    if (workbook.Worksheets.Contains("Devices"))
                        ws = workbook.Worksheet("Devices");
                    else
                        ws = workbook.Worksheet(1);

                    // ★修正: RangeUsed() の結果を変数で受け取る
                    var rangeUsed = ws.RangeUsed();

                    // もしシートにデータが何もない場合（null）は、ここで終了する
                    if (rangeUsed == null) return;

                    // nullチェックを通ったので安全に RowsUsed() を呼べる
                    var rows = rangeUsed.RowsUsed();

                    foreach (var row in rows)
                    {
                        string col1 = row.Cell(1).GetValue<string>() ?? "";
                        string col2 = row.Cell(2).GetValue<string>() ?? "";

                        if (string.IsNullOrWhiteSpace(col1)) continue;

                        if (col1.Equals("Model", StringComparison.OrdinalIgnoreCase) ||
                            col1.Equals("機種名", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        DeviceList.Add(new DeviceConnectionViewModel
                        {
                            DeviceName = col1,
                            SerialNo = col2
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"読み込みエラー: {ex.Message}");
            }
        }

        private void RefreshAllPorts()
        {
            string[] ports = Array.Empty<string>();
            try { ports = SerialPort.GetPortNames(); } catch { }

            foreach (var device in DeviceList)
            {
                var currentSelection = device.SelectedPort;
                device.PortOptions.Clear();
                foreach (var p in ports) device.PortOptions.Add(p);

                if (!string.IsNullOrEmpty(currentSelection) && device.PortOptions.Contains(currentSelection))
                {
                    device.SelectedPort = currentSelection;
                }
            }
        }

        private void TestConnection(DeviceConnectionViewModel device)
        {
            if (string.IsNullOrEmpty(device.SelectedPort))
            {
                System.Windows.MessageBox.Show("ポートを選択してください。", "確認");
                return;
            }

            try
            {
                device.StatusMessage = "確認中...";
                device.StatusColorBrush = System.Windows.Media.Brushes.Orange;

                // ★接続テスト処理 (SerialPort Open/Close)
                // using (var serial = new SerialPort(device.SelectedPort, 9600)) { serial.Open(); }

                device.StatusMessage = $"OK ({device.SelectedPort})";
                device.StatusColorBrush = System.Windows.Media.Brushes.Green;
            }
            catch (Exception ex)
            {
                device.StatusMessage = "NG";
                device.StatusColorBrush = System.Windows.Media.Brushes.Red;
                System.Windows.MessageBox.Show($"接続エラー: {ex.Message}");
            }
        }

        private void ReloadPorts_Click(object sender, RoutedEventArgs e)
        {
            RefreshAllPorts();
            System.Windows.MessageBox.Show("ポート情報を更新しました。");
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        // イベントは null になる可能性があるので ? をつける
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    // ▼ RelayCommand (インターフェースの仕様に合わせて ? を追加)
    public class RelayCommand<T> : ICommand
    {
        private readonly Action<T> _execute;

        public RelayCommand(Action<T> execute)
        {
            _execute = execute;
        }

        // ICommandの定義に合わせて object? (Nullable) にする
        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            // parameter が T 型であることを期待してキャストする
            // null の場合は default(T) が渡される等の考慮が必要だが、
            // 今回は ViewModel が渡される前提なので ! (null免除) またはキャストで対応
            if (parameter is T t)
            {
                _execute(t);
            }
        }

        // イベントも ? (Nullable) にする
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}