using System;
using System.Globalization;
using System.Linq;

namespace OpcDaTest
{
    // 드라이버에서 비즈니스까지 전달하는 공통 데이터.
    // DataChanged의 한 번의 콜백에는 여러 TagData가 포함될 수 있다.
    public sealed class TagData
    {
        public string Name { get; set; }
        public object Value { get; set; }
        public int Error { get; set; }
        public int Quality { get; set; }
        public DateTime ReceivedAt { get; set; }
        public string Source { get; set; }

        // OPC DA quality 상위 2비트: 0xC0 = Good.
        // HRESULT가 실패한 값, Bad/Uncertain quality는 업무 처리에 사용하지 않는다.
        public bool IsGood
        {
            get { return Error >= 0 && (Quality & 0xC0) == 0xC0; }
        }

        public string QualityText
        {
            get
            {
                string label = Error < 0 ? "Error" :
                    (Quality & 0xC0) == 0xC0 ? "Good" :
                    (Quality & 0xC0) == 0x40 ? "Uncertain" : "Bad";
                return label + " (0x" + Quality.ToString("X4") + ")";
            }
        }

        public static string FormatValue(object value)
        {
            if (value == null)
            {
                return "(null)";
            }
            Array array = value as Array;
            if (array != null)
            {
                // 화면에는 최대 16개만 표시한다. 실제 Value는 그대로 유지된다.
                return "[" + string.Join(", ", array.Cast<object>().Take(16).Select(FormatValue))
                    + (array.Length > 16 ? ", ..." : "") + "]";
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static string Hex(int error)
        {
            return "0x" + unchecked((uint)error).ToString("X8");
        }
    }
}
