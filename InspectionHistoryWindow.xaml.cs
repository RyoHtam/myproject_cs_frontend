using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace DainichiWpf04
{
    // ▼ 1チャンネル分のデータモデル
    public class ChannelItem
    {
        public int Number { get; set; }           // No.1~10
        public string? ValueText { get; set; }     // 表示数値
        public string? Status { get; set; }        // "Normal", "Short", "Open" (XAMLのTrigger判定用)
    }

    // ▼ ウィンドウの裏側コード
    public partial class InspectionHistoryWindow : Window, INotifyPropertyChanged
    {
        // -----------------------------------------------------
        // Binding用プロパティ
        // -----------------------------------------------------

        // 日付選択（未選択もあり得るので DateTime? にしています）
        private DateTime? _selectedDate;
        public DateTime? SelectedDate
        {
            get => _selectedDate;
            set
            {
                if (_selectedDate != value)
                {
                    _selectedDate = value;
                    OnPropertyChanged();

                    // 日付が選択されたらデータを読み込み直す
                    if (value.HasValue)
                    {
                        LoadDataForDate(value.Value);
                    }
                }
            }
        }

        // 画面に表示する10chデータリスト
        public ObservableCollection<ChannelItem> DisplayChannels { get; set; } = new ObservableCollection<ChannelItem>();

        // マスタ抵抗の表示フラグ
        // 変数名は便宜上 Is1T, Is10T のままですが、画面表示は 1,000G, 10,000G になります
        private bool _is100G;
        public bool Is100G { get => _is100G; set { _is100G = value; OnPropertyChanged(); } }

        private bool _is1T; // 1,000 GΩ
        public bool Is1T { get => _is1T; set { _is1T = value; OnPropertyChanged(); } }

        private bool _is10T; // 10,000 GΩ
        public bool Is10T { get => _is10T; set { _is10T = value; OnPropertyChanged(); } }


        // -----------------------------------------------------
        // コンストラクタ
        // -----------------------------------------------------
        public InspectionHistoryWindow()
        {
            InitializeComponent();
            this.DataContext = this; // Bindingのコンテキストを自分自身に設定

            // 初期表示：今日の日付
            SelectedDate = DateTime.Today;
        }

        // -----------------------------------------------------
        // データ読み込みロジック (ダミー)
        // -----------------------------------------------------
        private void LoadDataForDate(DateTime date)
        {
            // 本来はここでCSVやExcelからデータを取得します
            GenerateMockData(date);
        }

        private void GenerateMockData(DateTime date)
        {
            DisplayChannels.Clear();
            var rand = new Random();

            // 基準値のシミュレーション
            double baseValue = 100;

            // 日付によってマスタ抵抗の種類を変えてみる（シミュレーション）
            if (date.Date == DateTime.Today)
            {
                // 今日: 100 GΩ
                Is100G = true; Is1T = false; Is10T = false;
                baseValue = 100;
            }
            else if (date.Date == DateTime.Today.AddDays(-1))
            {
                // 昨日: 1,000 GΩ (旧 1T)
                Is100G = false; Is1T = true; Is10T = false;
                baseValue = 1000;
            }
            else
            {
                // それ以外: 10,000 GΩ (旧 10T)
                Is100G = false; Is1T = false; Is10T = true;
                baseValue = 10000;
            }

            // 10チャンネル分のデータ生成
            for (int i = 1; i <= 10; i++)
            {
                // 基準値 ±1% 程度の揺らぎ
                double val = baseValue + (baseValue * (rand.NextDouble() * 0.02 - 0.01));

                string status = "Normal";
                string text = val.ToString("F1"); // 小数点1桁まで表示

                // テスト用に一部を異常値にする（今日の日付の場合のみ）
                if (date.Date == DateTime.Today)
                {
                    if (i == 3)
                    {
                        text = "0.02"; // ショート
                        status = "Short";
                    }
                    else if (i == 7)
                    {
                        text = "----"; // 断線
                        status = "Open";
                    }
                }

                DisplayChannels.Add(new ChannelItem
                {
                    Number = i,
                    ValueText = text,
                    Status = status
                });
            }
        }

        // -----------------------------------------------------
        // イベントハンドラ
        // -----------------------------------------------------

        // 印刷ボタン
        private void Print_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.MessageBox.Show("帳票印刷を実行します。", "印刷", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // 閉じるボタン
        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        // -----------------------------------------------------
        // INotifyPropertyChanged 実装
        // -----------------------------------------------------
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}