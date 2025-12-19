

using WF = System.Windows.Forms;          // WinFormsのダイアログ等
using SD = System.Drawing;                // WinForms系の Color 変換にだけ使う
using SWM = System.Windows.Media;          // ← WPF の Color はこれで統一
using System.Windows;
using System.Windows.Media;


namespace DainichiWpf04
{
    public partial class ChartSettingsDialog : Window
    {
        //グラフの配色を受け取る
        public SWM.Color VrBgColor { get; private set; } 
        public SWM.Color VrGridColor { get; private set; }
        public SWM.Color VrLineColor { get; private set; }
        public SWM.Color RrBgColor { get; private set; }
        public SWM.Color RrGridColor { get; private set; }
        public SWM.Color RrLineColor { get; private set; }

        public ChartSettingsDialog(
            SWM.Color vrBg, SWM.Color vrGrid, SWM.Color vrLine,
            SWM.Color rrBg, SWM.Color rrGrid, SWM.Color rrLine)
        {
            InitializeComponent();

            VrBgColor = vrBg; VrGridColor = vrGrid; VrLineColor = vrLine;
            RrBgColor = rrBg; RrGridColor = rrGrid; RrLineColor = rrLine;

            ApplyPreview();
        }

        private void ApplyPreview()
        {
            VrBg.Background = new SolidColorBrush(VrBgColor);
            VrGrid.Background = new SolidColorBrush(VrGridColor);
            VrLine.Background = new SolidColorBrush(VrLineColor);

            RrBg.Background = new SolidColorBrush(RrBgColor);
            RrGrid.Background = new SolidColorBrush(RrGridColor);
            RrLine.Background = new SolidColorBrush(RrLineColor);
        }

        private static SWM.Color PickColor(SWM.Color current)
        {
            using var cd = new WF.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.A, current.R, current.G, current.B)
            };
            return (cd.ShowDialog() == WF.DialogResult.OK)
                ? SWM.Color.FromArgb(cd.Color.A, cd.Color.R, cd.Color.G, cd.Color.B)
                : current;
        }

        private void PickVrBg_Click(object _, RoutedEventArgs __) { VrBgColor = PickColor(VrBgColor); ApplyPreview(); }
        private void PickVrGrid_Click(object _, RoutedEventArgs __) { VrGridColor = PickColor(VrGridColor); ApplyPreview(); }
        private void PickVrLine_Click(object _, RoutedEventArgs __) { VrLineColor = PickColor(VrLineColor); ApplyPreview(); }

        private void PickRrBg_Click(object _, RoutedEventArgs __) { RrBgColor = PickColor(RrBgColor); ApplyPreview(); }
        private void PickRrGrid_Click(object _, RoutedEventArgs __) { RrGridColor = PickColor(RrGridColor); ApplyPreview(); }
        private void PickRrLine_Click(object _, RoutedEventArgs __) { RrLineColor = PickColor(RrLineColor); ApplyPreview(); }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
