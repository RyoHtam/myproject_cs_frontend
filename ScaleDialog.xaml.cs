using System.Globalization;
using System.Windows;

namespace DainichiWpf04   // ← XAMLの x:Class="DainichiWpf04.ScaleDialog" と一致させる
{
    public partial class ScaleDialog : Window
    {
        public double MinValue { get; private set; }
        public double MaxValue { get; private set; }

        public ScaleDialog(double currentMin = 0, double currentMax = 200)
        {
            InitializeComponent();

            // 初期表示（呼び出し側から値を渡す場合に備えて）
            MinBox.Text = currentMin.ToString("0.###", CultureInfo.InvariantCulture);
            MaxBox.Text = currentMax.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // OKボタンクリック
        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!double.TryParse(MinBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
            {
                System.Windows.MessageBox.Show(this, "最小値(%)が数値として解釈できません。", "入力エラー",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                MinBox.Focus(); MinBox.SelectAll();
                return;
            }
            if (!double.TryParse(MaxBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
            {
                System.Windows.MessageBox.Show(this, "最大値(%)が数値として解釈できません。", "入力エラー",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                MaxBox.Focus(); MaxBox.SelectAll();
                return;
            }
            if (max <= min)
            {
                System.Windows.MessageBox.Show(this, "最大値は最小値より大きい必要があります。", "入力エラー",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            MinValue = min;
            MaxValue = max;
            DialogResult = true;   // 呼び出し側の ShowDialog() が true で返る
            Close();
        }

        // キャンセル（×ボタンでも IsCancel="True" ボタンでも閉じる）
        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
