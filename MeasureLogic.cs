using System;

namespace DainichiWpf04
{
    public static class MeasureLogic
    {
        /// <summary>
        /// 体積抵抗率(Volume Resistivity)を計算する
        /// </summary>
        /// <param name="resistanceOhms">測定抵抗値 (Ω)</param>
        /// <param name="thicknessCm">シート厚 (cm)</param>
        /// <param name="electrodeType">電極タイプ ("φ50", "φ70" など)</param>
        /// <returns>体積抵抗率 (Ωcm)</returns>
        public static double CalculateVolumeResistivity(double resistanceOhms, double thicknessCm, string electrodeType)
        {
            if (thicknessCm <= 0) return 0;

            // 電極直径 D (cm)
            double diameterCm = 5.0; // デフォルト φ50

            if (electrodeType.Contains("70"))
            {
                diameterCm = 7.0;
            }
            else if (electrodeType.Contains("100"))
            {
                diameterCm = 10.0;
            }
            // 必要に応じて他のサイズも追加

            // 旧C++コードの計算式: (Val * PI * dElectrode^2) / (4 * Sheet)
            // ρv = R * (A / t) = R * (π * D^2 / 4) / t

            double dElectrodeSq = diameterCm * diameterCm; // D^2
            double rho = (resistanceOhms * Math.PI * dElectrodeSq) / (4.0 * thicknessCm);

            return rho;
        }

        /// <summary>
        /// 判定を行う
        /// </summary>
        public static string Judge(double value, double criteria)
        {
            // criteria (判定基準値) 以上なら OK
            return (value >= criteria) ? "OK" : "NG";
        }
    }
}