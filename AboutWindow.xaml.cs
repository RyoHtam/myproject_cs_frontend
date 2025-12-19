using System;
using System.Reflection; // バージョン取得用
using System.Windows;

namespace DainichiWpf04
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();

            // アセンブリ情報の取得
            var assembly = Assembly.GetExecutingAssembly();
            var name = assembly.GetName();

            // バージョン番号を表示 (Major.Minor.Build)
            // 例: Version 1.0.0
            if (name.Version != null)
            {
                TxtVersion.Text = $"Version {name.Version.Major}.{name.Version.Minor}.{name.Version.Build}";
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}