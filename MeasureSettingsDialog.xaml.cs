using System;
using System.Text.RegularExpressions;
using System.Windows;

namespace DainichiWpf04
{
    public enum AverageMode { Off, Hold, Auto }

    public class MeasureSettingsResult
    {
        public int VoltageV { get; set; }          // 出力電圧 [V]
        public int ChargeMinutes { get; set; }     // 充電 分
        public int ChargeSeconds { get; set; }     // 充電 秒
        public int RetryCount { get; set; }        // リトライ回数
        public AverageMode AvgMode { get; set; }   // 平均モード
        public int AvgCount { get; set; }          // 平均回数（Off時は未使用）
    }

    public partial class MeasureSettingsDialog : Window
    {
        public MeasureSettingsResult? Result { get; private set; }

        public MeasureSettingsDialog(int? voltageV = null, int? chMin = null, int? chSec = null,
                                     int? retry = null, AverageMode? avgMode = null, int? avgCount = null)
        {
            InitializeComponent();

            // 既定値 or 引数を初期表示
            TbVoltage.Text = (voltageV ?? 0).ToString();
            TbChargeMin.Text = (chMin ?? 0).ToString();
            TbChargeSec.Text = (chSec ?? 1).ToString();
            TbRetry.Text = (retry ?? 1).ToString();

            switch (avgMode ?? AverageMode.Off)
            {
                case AverageMode.Off: RbAvgOff.IsChecked = true; break;
                case AverageMode.Hold: RbAvgHold.IsChecked = true; break;
                case AverageMode.Auto: RbAvgAuto.IsChecked = true; break;
            }
            TbAvgCount.Text = (avgCount ?? 2).ToString();
            // ← ここで直接呼ぶ代わりに（または併用で）Loaded後に呼ぶ
            // UpdateAvgCountEnabled();
            this.Loaded += (_, __) => UpdateAvgCountEnabled();


        }



        // 数値のみ許可（負号なしの整数）
        private static readonly Regex _reNum = new(@"^\d+$");
        private void NumberOnly_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
        {
            e.Handled = !_reNum.IsMatch(e.Text);
        }

        private void AvgMode_Checked(object sender, RoutedEventArgs e) => UpdateAvgCountEnabled();



        private void UpdateAvgCountEnabled()
        {

            // ★★ nullガード（初期化レース対策）★★
            if (RbAvgHold == null || RbAvgAuto == null || TbAvgCount == null)
                return;

            var enabled = (RbAvgHold.IsChecked == true) || (RbAvgAuto.IsChecked == true);
            TbAvgCount.IsEnabled = enabled;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            // 入力取り込み & ざっくりバリデーション
            if (!int.TryParse(TbVoltage.Text, out int v)) v = 0;
            if (!int.TryParse(TbChargeMin.Text, out int m)) m = 0;
            if (!int.TryParse(TbChargeSec.Text, out int s)) s = 0;
            if (!int.TryParse(TbRetry.Text, out int r)) r = 1;
            if (!int.TryParse(TbAvgCount.Text, out int ac)) ac = 2;

            // 範囲調整（必要に応じて変更）
            v = Math.Max(0, v);
            m = Math.Max(0, m);
            s = Math.Clamp(s, 0, 59);
            r = Math.Max(0, r);
            ac = Math.Max(1, ac);

            var mode =
                RbAvgAuto.IsChecked == true ? AverageMode.Auto :
                RbAvgHold.IsChecked == true ? AverageMode.Hold :
                AverageMode.Off;

            // Off のときは AvgCount は使わないが、値は入れておく
            Result = new MeasureSettingsResult
            {
                VoltageV = v,
                ChargeMinutes = m,
                ChargeSeconds = s,
                RetryCount = r,
                AvgMode = mode,
                AvgCount = ac
            };

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    }
}
