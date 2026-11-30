using System;
using System.Globalization;
using System.Net;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RobotMCPBridge
{
    internal static class TrialGuard
    {
        // 6-month trial expiry: 2027-06-01 23:59:59 UTC
        private static readonly DateTime ExpiryUtc = new DateTime(2027, 6, 1, 23, 59, 59, DateTimeKind.Utc);
        private const string RegSubKey = @"Software\Itqan\RobotMCP";
        private const string RegValueName = "SyncState";
        private static readonly byte[] StateMask = new byte[] { 0x49, 0x74, 0x71, 0x61, 0x6E, 0x32, 0x30, 0x32, 0x37 };

        private static bool _evaluated;
        private static bool _expired;
        private static string _reason = string.Empty;

        public static bool IsExpired(out string reason)
        {
            if (_evaluated)
            {
                reason = _reason;
                return _expired;
            }

            DateTime nowUtc = DateTime.UtcNow;
            DateTime? onlineUtc = TryFetchOnlineUtc();
            DateTime lastSeenUtc = LoadLastSeenUtc();

            DateTime effectiveUtc = nowUtc;
            if (onlineUtc.HasValue && onlineUtc.Value > effectiveUtc)
            {
                effectiveUtc = onlineUtc.Value;
            }

            // Detect backward clock tampering (beyond 12 hours tolerance)
            if (lastSeenUtc > DateTime.MinValue && nowUtc.AddHours(12) < lastSeenUtc)
            {
                _expired = true;
                _reason = "تم اكتشاف تعديل في تاريخ النظام.";
                _evaluated = true;
                reason = _reason;
                return true;
            }

            if (lastSeenUtc > effectiveUtc)
            {
                effectiveUtc = lastSeenUtc;
            }

            SaveLastSeenUtc(effectiveUtc);

            if (effectiveUtc > ExpiryUtc)
            {
                _expired = true;
                _reason = "انتهت الفترة التجريبية المجانية (6 أشهر) بتاريخ 2027-06-01.";
            }
            else
            {
                _expired = false;
                _reason = string.Empty;
            }

            _evaluated = true;
            reason = _reason;
            return _expired;
        }

        public static void ShowExpiredDialog()
        {
            string reason;
            IsExpired(out reason);

            string message =
                "انتهت صلاحية النسخة التجريبية لإضافة Robot 2025 AI & MCP.\n" +
                (string.IsNullOrEmpty(reason) ? "" : reason + "\n") +
                "\n" +
                "لتجديد الاشتراك أو الحصول على النسخة الكاملة، يرجى التواصل مع:\n" +
                "إتقان للخدمات الهندسية والاستشارات\n\n" +
                "• واتساب وتلجرام (اتصال):\n  \u200E+967776486621\n" +
                "• واتساب وتلجرام:\n  \u200E+967774650445\n" +
                "• البريد الإلكتروني:\n" +
                "  itqan.engineeringservices@gmail.com\n" +
                "  zanali2382019@gmail.com";

            MessageBox.Show(
                message,
                "انتهاء الفترة التجريبية — إتقان للخدمات الهندسية والاستشارات",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        private static DateTime? TryFetchOnlineUtc()
        {
            string[] urls = new[]
            {
                "https://www.google.com/generate_204",
                "https://www.microsoft.com",
                "https://cloudflare.com"
            };

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }

            foreach (string url in urls)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "HEAD";
                    req.Timeout = 2500;
                    req.ReadWriteTimeout = 2500;
                    req.AllowAutoRedirect = false;

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        string dateHeader = resp.Headers["Date"];
                        DateTime parsed;
                        if (!string.IsNullOrEmpty(dateHeader) &&
                            DateTime.TryParse(
                                dateHeader,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                                out parsed))
                        {
                            return parsed.ToUniversalTime();
                        }
                    }
                }
                catch
                {
                    // Ignore and try next endpoint or fall back to local/cached time
                }
            }

            return null;
        }

        private static DateTime LoadLastSeenUtc()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegSubKey))
                {
                    if (key == null) return DateTime.MinValue;
                    string encoded = key.GetValue(RegValueName) as string;
                    if (string.IsNullOrEmpty(encoded)) return DateTime.MinValue;

                    byte[] data = Convert.FromBase64String(encoded);
                    for (int i = 0; i < data.Length; i++)
                    {
                        data[i] ^= StateMask[i % StateMask.Length];
                    }
                    string text = Encoding.UTF8.GetString(data);
                    long ticks;
                    if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks))
                    {
                        return new DateTime(ticks, DateTimeKind.Utc);
                    }
                }
            }
            catch { }

            return DateTime.MinValue;
        }

        private static void SaveLastSeenUtc(DateTime utc)
        {
            try
            {
                string text = utc.Ticks.ToString(CultureInfo.InvariantCulture);
                byte[] data = Encoding.UTF8.GetBytes(text);
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] ^= StateMask[i % StateMask.Length];
                }
                string encoded = Convert.ToBase64String(data);

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegSubKey))
                {
                    if (key != null)
                    {
                        key.SetValue(RegValueName, encoded, RegistryValueKind.String);
                    }
                }
            }
            catch { }
        }
    }
}

