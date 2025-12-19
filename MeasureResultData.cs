using System.ComponentModel; // 画面に「値が変わったよ」と知らせる機能を使う
using System.Runtime.CompilerServices; // 呼び出し元の名前（"Lot"とか）を自動で取得する
using System.Windows; //Visibilityを使う


namespace DainichiWpf04
{
    // ======================================================================
    // 【表の1行分のデータ】を表すクラスです
    // MainWindowの表（DataGrid）に表示したい項目をすべてここに用意します。
    // ======================================================================
    public class MeasureResultData : INotifyPropertyChanged
    {
        // --- データを裏で持っておくための変数（フィールド） ---
        // ここには初期値として空文字 "" や 0 を入れておきます。
        private string _no = "";
        private string _lot = "";
        private string _sampleName = ""; // ここに「シート厚」などを文字として表示します

        // ※計算に使うための「数値」としてのシート厚は、裏でこっそり持っておきます
        private double _thickness1;
        private double _thickness2;

        private string _measuredOhm = "";       // 測定値（Ω）
        private string _volumeResistivity = ""; // 体積抵抗値（Ωcm）
        private string _judge = "";             // 判定（OK/NG）

        // 抵抗残率（3種類）
        private string _vsBlank = "";  // 対ブランク
        private string _prevData = ""; // 対前データ
        private string _vsStd = "";    // 対Std

        private string _memo = "";     // メモ欄

        //2枚目の表示・非表示を切り替えるフラグ
        private bool _isSheet2Visible = false;

        public bool IsSheet2Visible
        {
            get => _isSheet2Visible;
            set
            {
                if (_isSheet2Visible != value)
                {
                    _isSheet2Visible = value;
                    OnPropertyChanged();
                    // フラグが変わったら、画面用の Visibility も更新通知する
                    OnPropertyChanged(nameof(Sheet2Visibility));
                }
            }
        }

        // 画面（XAML）が直接使える形 (Visible か Collapsed か) に変換して返す
        public Visibility Sheet2Visibility => _isSheet2Visible ? Visibility.Visible : Visibility.Collapsed;

        // ======================================================================
        // --- 表（View）とつなぐための「窓口」（プロパティ） ---
        // 画面はこの「プロパティ」を通してデータを読み書きします。
        // ======================================================================

        // No.（行番号）
        public string No
        {
            get => _no; // 値を画面に渡す
            set
            {
                // 値が書き換えられたら...
                if (_no != value)
                {
                    _no = value; // 新しい値を保存して
                    OnPropertyChanged(); // 「画面さん、Noが変わりましたよ！」と通知する
                }
            }
        }

        // ロット番号
        public string Lot
        {
            get => _lot;
            set { if (_lot != value) { _lot = value; OnPropertyChanged(); } }
        }

        // シート厚（表示用文字列）
        // XAMLの Binding="{Binding SampleName}" とつながっています
        public string SampleName
        {
            get => _sampleName;
            set { if (_sampleName != value) { _sampleName = value; OnPropertyChanged(); } }
        }

        // 測定値（Ω）
        public string MeasuredOhm
        {
            get => _measuredOhm;
            set { if (_measuredOhm != value) { _measuredOhm = value; OnPropertyChanged(); } }
        }

        // 体積抵抗値（Ωcm）
        public string VolumeResistivity
        {
            get => _volumeResistivity;
            set { if (_volumeResistivity != value) { _volumeResistivity = value; OnPropertyChanged(); } }
        }

        // 判定（OK / NG）
        public string Judge
        {
            get => _judge;
            set { if (_judge != value) { _judge = value; OnPropertyChanged(); } }
        }

        // --- 以下、抵抗残率などの項目 ---

        public string VsBlank
        {
            get => _vsBlank;
            set { if (_vsBlank != value) { _vsBlank = value; OnPropertyChanged(); } }
        }

        public string PrevData
        {
            get => _prevData;
            set { if (_prevData != value) { _prevData = value; OnPropertyChanged(); } }
        }

        public string VsStd
        {
            get => _vsStd;
            set { if (_vsStd != value) { _vsStd = value; OnPropertyChanged(); } }
        }

        public string Memo
        {
            get => _memo;
            set { if (_memo != value) { _memo = value; OnPropertyChanged(); } }
        }

        // ======================================================================
        // --- 計算用の数値データ（画面には直接出さないが重要なデータ） ---
        // ======================================================================

        // シート厚1（数値）
        public double Thickness1
        {
            get => _thickness1;
            set
            {
                _thickness1 = value;

                OnPropertyChanged();
                // ※ここがポイント！
                // 数値としての厚みが変わったら、画面表示用の「SampleName」も自動更新します
                UpdateSampleNameDisplay();
            }
        }

        // シート厚2（数値）
        public double Thickness2
        {
            get => _thickness2;
            set
            {
                _thickness2 = value;

                OnPropertyChanged();
                UpdateSampleNameDisplay();
            }
        }

        // シート厚の数値を、画面表示用の文字（例: "0.050/0.050"）に変換する処理
        private void UpdateSampleNameDisplay()
        {
            // もし2枚目の厚みがあれば「スラッシュ区切り」で表示
            if (_thickness2 > 0)
            {
                // :0.000 は「小数点以下3桁まで表示する」という意味です
                SampleName = $"{_thickness1:0.000}/{_thickness2:0.000}";
            }
            else
            {
                // 1枚だけならそのまま表示
                SampleName = $"{_thickness1:0.000}";
            }
        }

        // ======================================================================
        // --- おまじないエリア（変更通知の仕組み） ---
        // ======================================================================

        // 「何かが変わったよ」というイベント
        public event PropertyChangedEventHandler? PropertyChanged;

        // 変更通知を送るメソッド
        // [CallerMemberName] のおかげで、"Lot" とか名前を書かなくても自動で通知してくれます
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}