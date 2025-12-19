using System;
using System.Windows;
using System.IO;

namespace DainichiWpf04
{
    public partial class RefResistDialog : Window
    {
        public RefResistDialog()
        {
            InitializeComponent();
        }

        // 選択中レンジを取得（必要に応じて使ってください）
        public string SelectedRange =>
            Rb10000G.IsChecked == true ? "10000GΩ" :
            Rb1000G.IsChecked == true ? "1000GΩ" : "100GΩ";

        // RefResistDialog.xaml.cs に追加するメソッド例

        private void SaveInspectionLog(string value, string result, string person)
        {
            try
            {
                string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InspectionLog.csv");
                string date = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss");

                // CSV形式で追記: 日時,測定値,判定,担当者
                string line = $"{date},{value},{result},{person}\n";

                File.AppendAllText(path, line, System.Text.Encoding.UTF8);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("点検ログ保存エラー: " + ex.Message);
            }
        }

        // 各「＜測定」ボタンの共通ハンドラ（Tagに1～10が入っている）
        private void Measure_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.Tag is not string tag) return;
            if (!int.TryParse(tag, out int no)) return;

            // ここで実機計測を呼び出し、結果(GΩ)を該当TextBoxへ反映
            // double measured = DoMeasure(SelectedRange, no);
            // SetText(no, measured);

            // デモ：ダミー値を入れる
            double measured = 123.456 + no;
            SetText(no, measured);
        }

        private void SetText(int no, double value)
        {
            var text = value.ToString("0.###");
            switch (no)
            {
                case 1: TbR1.Text = text; break;
                case 2: TbR2.Text = text; break;
                case 3: TbR3.Text = text; break;
                case 4: TbR4.Text = text; break;
                case 5: TbR5.Text = text; break;
                case 6: TbR6.Text = text; break;
                case 7: TbR7.Text = text; break;
                case 8: TbR8.Text = text; break;
                case 9: TbR9.Text = text; break;
                case 10: TbR10.Text = text; break;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
