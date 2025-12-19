using System.Windows;

namespace DainichiWpf04
{
    public partial class Sm7110TestDialog : Window
    {
        public int SelectedChannel => RbCh1.IsChecked == true ? 1 : 6;
        public string ReceivedText => TxtRecv.Text;

        public Sm7110TestDialog()
        {
            InitializeComponent();
        }

        // ここは実機連携前のダミー動作（通信実装時に差し替え）
        private void BtnContactCheck_Click(object sender, RoutedEventArgs e)
        {
            // 接触チェックの擬似応答
            TxtRecv.Text = $"CH{SelectedChannel}: 接触OK";
            BtnMeasure.IsEnabled = true;    // 接触OKになったら測定ボタンを解放
        }

        private void BtnMeasure_Click(object sender, RoutedEventArgs e)
        {
            // 測定の擬似応答
            TxtRecv.Text = $"CH{SelectedChannel}: 測定開始 ... （ダミー）";
            // 実機実装ではここでコマンド送信→受信文字列を TxtRecv.Text に反映
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
