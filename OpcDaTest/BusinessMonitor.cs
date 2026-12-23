using System;
using System.Collections.Generic;

namespace OpcDaTest
{
    // UI 스레드에서만 호출한다. 이 클래스는 OPC SDK를 직접 참조하지 않는다.
    // 실제 MES 업무도 이런 식으로 통신 드라이버와 분리할 수 있다.
    public sealed class BusinessMonitor
    {
        private readonly Dictionary<string, TagData> _latest =
            new Dictionary<string, TagData>(StringComparer.Ordinal);

        public string EdgeTag { get; set; }
        public long RisingEdges { get; private set; }

        public void Reset()
        {
            _latest.Clear();
            RisingEdges = 0;
        }

        public bool Apply(TagData data, bool allowEdge = true)
        {
            TagData previous;
            bool hadPrevious = _latest.TryGetValue(data.Name, out previous);

            // 불량 quality도 저장해서 현재 값이 신뢰 불가함을 나타낸다.
            // 설비의 Bad -> Good 복구나 첫 수신을 Rising Edge로 착각하지 않는다.
            _latest[data.Name] = data;
            bool rising = allowEdge && data.Name == EdgeTag && hadPrevious &&
                previous.IsGood && data.IsGood &&
                previous.Value is bool && data.Value is bool &&
                !(bool)previous.Value && (bool)data.Value;

            if (rising)
            {
                RisingEdges++;
            }
            return rising;
        }

        public bool TryGetLatest(string tagName, out TagData data)
        {
            return _latest.TryGetValue(tagName, out data);
        }
    }
}
