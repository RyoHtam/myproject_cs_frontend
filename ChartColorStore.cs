using System;
using System.IO;
using System.Linq;
using System.Windows;
using SWM = System.Windows.Media;
using ClosedXML.Excel;

namespace DainichiWpf04
{
    public static class ChartColorStore
    {
        // ★保存先（実行フォルダ直下）
        public static string XlsxPath =>
#if DEBUG
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\", "MasterData.xlsx"));
#else
    Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DainichiWpf04", "MasterData.xlsx");
#endif

        private const string SheetName = "ChartColors";

        private static string ToHex(SWM.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        private static SWM.Color FromHex(string hex)
        {
            try { return (SWM.Color)SWM.ColorConverter.ConvertFromString(hex)!; }
            catch { return SWM.Colors.Transparent; }
        }

        public static void Save(
            SWM.Color vrBg, SWM.Color vrGrid, SWM.Color vrLine,
            SWM.Color rrBg, SWM.Color rrGrid, SWM.Color rrLine)
        {
            try
            {
                // ディレクトリ確保
                Directory.CreateDirectory(Path.GetDirectoryName(XlsxPath)!);

                using var wb = File.Exists(XlsxPath)
                    ? new XLWorkbook(XlsxPath)   // 既存を開く
                    : new XLWorkbook();          // 新規

                // シート取得（なければ作成）
                var ws = wb.Worksheets.FirstOrDefault(w => w.Name == SheetName)
                         ?? wb.AddWorksheet(SheetName);

                // 見出し
                ws.Cell("A1").Value = "Key";
                ws.Cell("B1").Value = "Hex";
                ws.Cell("C1").Value = "Note";

                void Put(int row, string key, SWM.Color c, string note)
                {
                    ws.Cell(row, 1).Value = key;
                    ws.Cell(row, 2).Value = ToHex(c);
                    ws.Cell(row, 3).Value = note;
                }

                Put(2, "VrBg", vrBg, "体積抵抗 背景");
                Put(3, "VrGrid", vrGrid, "体積抵抗 グリッド");
                Put(4, "VrLine", vrLine, "体積抵抗 線");
                Put(5, "RrBg", rrBg, "抵抗残率 背景");
                Put(6, "RrGrid", rrGrid, "抵抗残率 グリッド");
                Put(7, "RrLine", rrLine, "抵抗残率 線");

                // 保存（既存は Save、新規は SaveAs）
                if (File.Exists(XlsxPath)) wb.Save();
                else wb.SaveAs(XlsxPath);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"色設定の保存に失敗しました。\n{XlsxPath}\n\n{ex.Message}",
                                "ChartColorStore.Save", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public static (SWM.Color vrBg, SWM.Color vrGrid, SWM.Color vrLine,
                       SWM.Color rrBg, SWM.Color rrGrid, SWM.Color rrLine) LoadOrDefaults()
        {
            var defVrBg = SWM.Colors.White;
            var defVrGrid = SWM.Color.FromRgb(0, 0, 160);
            var defVrLine = SWM.Color.FromRgb(0, 0, 160);
            var defRrBg = SWM.Colors.White;
            var defRrGrid = SWM.Color.FromRgb(0, 160, 0);
            var defRrLine = SWM.Color.FromRgb(0, 160, 0);

            if (!File.Exists(XlsxPath)) return (defVrBg, defVrGrid, defVrLine, defRrBg, defRrGrid, defRrLine);

            try
            {
                using var wb = new XLWorkbook(XlsxPath);
                var ws = wb.Worksheets.FirstOrDefault(w => w.Name == SheetName);
                if (ws == null) return (defVrBg, defVrGrid, defVrLine, defRrBg, defRrGrid, defRrLine);

                SWM.Color Get(string key, SWM.Color dflt)
                {
                    foreach (var row in ws.RowsUsed().Skip(1))
                    {
                        if (row.Cell(1).GetString() == key)
                        {
                            var hex = row.Cell(2).GetString();
                            var c = FromHex(hex);
                            return (c.A == 0 && c == SWM.Colors.Transparent) ? dflt : c;
                        }
                    }
                    return dflt;
                }

                return (
                    Get("VrBg", defVrBg),
                    Get("VrGrid", defVrGrid),
                    Get("VrLine", defVrLine),
                    Get("RrBg", defRrBg),
                    Get("RrGrid", defRrGrid),
                    Get("RrLine", defRrLine)
                );
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"色設定の読み込みに失敗しました。\n{XlsxPath}\n\n{ex.Message}",
                                "ChartColorStore.Load", MessageBoxButton.OK, MessageBoxImage.Warning);
                return (defVrBg, defVrGrid, defVrLine, defRrBg, defRrGrid, defRrLine);
            }
        }
    }
}
