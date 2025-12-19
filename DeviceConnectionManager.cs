using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Threading.Tasks;

namespace DainichiWpf04
{
    // 装置の役割名（ExcelのA列と完全に一致させる必要があります）
    public enum DeviceRole
    {
        Sm7110_1,
        Sm7420_1,
        Sm7110_2,
        Sm7420_2
    }

    /// <summary>
    /// USBシリアル通信(Virtual COM)でHIOKI計測器を自動認識・制御するクラス
    /// </summary>
    public class DeviceConnectionManager : IDisposable
    {
        // 接続済みポートの保持リスト
        private Dictionary<DeviceRole, SerialPort> _connectedPorts = new Dictionary<DeviceRole, SerialPort>();

        // 通信設定（HIOKI SMシリーズ標準: 9600bps, 8bit, ParityNone, Stop1, CR+LF）
        private const int BAUD_RATE = 9600;
        private const string NEWLINE = "\r\n";

        /// <summary>
        /// 全COMポートをスキャンし、指定されたシリアル番号を持つ機器を探して接続する
        /// </summary>
        /// <param name="expectedSerials">役割ごとの期待するシリアル番号リスト</param>
        public async Task<string> AutoConnectAsync(Dictionary<DeviceRole, string> expectedSerials)
        {
            // 既存の接続をリセット
            Dispose();
            _connectedPorts.Clear();

            var log = new System.Text.StringBuilder();
            log.AppendLine("--- 接続開始 ---");

            // PC上の全COMポートを取得
            string[] portNames = SerialPort.GetPortNames();
            log.AppendLine($"検出ポート: {string.Join(", ", portNames)}");

            if (portNames.Length == 0)
            {
                log.AppendLine("COMポートが見つかりません。");
                return log.ToString();
            }

            foreach (var portName in portNames)
            {
                await Task.Run(async () =>
                {
                    SerialPort? port = null;
                    try
                    {
                        // ポートを開く設定
                        port = new SerialPort(portName, BAUD_RATE, Parity.None, 8, StopBits.One);
                        port.NewLine = NEWLINE;
                        port.ReadTimeout = 500;  // タイムアウト0.5秒
                        port.WriteTimeout = 500;
                        port.Open();

                        // 機器情報を問い合わせ (*IDN?)
                        // 送信後、バッファをクリアしてから読み込むと安定します
                        port.DiscardInBuffer();
                        port.WriteLine("*IDN?");

                        // 応答を待つ（少しウェイトを入れる）
                        await Task.Delay(100);

                        string response = port.ReadLine().Trim();
                        // 応答例: "HIOKI,SM7110,123456789,V1.00"

                        log.AppendLine($"[{portName}] 応答: {response}");

                        var parts = response.Split(',');
                        if (parts.Length >= 3)
                        {
                            string model = parts[1];  // SM7110 or SM7420
                            string serial = parts[2]; // シリアル番号

                            // Excelから読んだ期待値リストと照合
                            foreach (var kvp in expectedSerials)
                            {
                                // シリアルが一致したらビンゴ
                                if (kvp.Value == serial)
                                {
                                    // ロックして辞書に追加
                                    lock (_connectedPorts)
                                    {
                                        if (!_connectedPorts.ContainsKey(kvp.Key))
                                        {
                                            _connectedPorts.Add(kvp.Key, port);
                                            log.AppendLine($"  => {kvp.Key} として登録 (S/N: {serial})");
                                            port = null; // 登録したのでCloseしないようにnull化
                                        }
                                        else
                                        {
                                            log.AppendLine($"  => 警告: {kvp.Key} は既に割り当て済みです。");
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // タイムアウトなどはここに来る
                        // log.AppendLine($"[{portName}] エラー: {ex.Message}");
                    }
                    finally
                    {
                        // 使わなかったポートは閉じる
                        if (port != null && port.IsOpen)
                        {
                            port.Close();
                            port.Dispose();
                        }
                    }
                });
            }

            // 結果
            log.AppendLine("----------------");
            log.AppendLine($"接続完了: {_connectedPorts.Count} / {expectedSerials.Count} 台");
            return log.ToString();
        }

        // 指定した役割が接続されているか
        public bool IsConnected(DeviceRole role)
        {
            return _connectedPorts.ContainsKey(role) && _connectedPorts[role].IsOpen;
        }

        // コマンド送信（書き込みのみ）
        public void SendCommand(DeviceRole role, string command)
        {
            if (IsConnected(role))
            {
                try
                {
                    _connectedPorts[role].WriteLine(command);
                    Debug.WriteLine($"SEND({role}): {command}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"SEND ERROR({role}): {ex.Message}");
                }
            }
        }

        // クエリ送信（書き込み＆応答読み取り）
        public string Query(DeviceRole role, string command)
        {
            if (IsConnected(role))
            {
                try
                {
                    var port = _connectedPorts[role];
                    port.DiscardInBuffer();
                    port.WriteLine(command);
                    Debug.WriteLine($"QUERY({role}): {command}");

                    string res = port.ReadLine().Trim();
                    Debug.WriteLine($"RECV ({role}): {res}");
                    return res;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"QUERY ERROR({role}): {ex.Message}");
                }
            }
            return "";
        }

        public void Dispose()
        {
            foreach (var port in _connectedPorts.Values)
            {
                if (port.IsOpen) port.Close();
                port.Dispose();
            }
            _connectedPorts.Clear();
        }
    }
}