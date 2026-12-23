# OpcDaTest 화면 사용 설명서

OPCDA.NET 기반 WinForms 테스트 프로그램의 화면 구성, 버튼 기능과 시험 방법을 설명한다. KEPServerEX V6의 로컬 Simulator로 먼저 확인한다. 실제 운영 설비에는 임의로 Write하지 않는다.

- 실행 환경/DLL 설치: [README](../README.md)
- OPC 통신 구조/코드 해설: [OPC-DA 실무 정리](OPC-DA_%EC%A0%95%EB%A6%AC.md)

## 1. 화면 구성

아래는 화면의 구성도이며 실제 캡처가 아니다.

```text
┌─────────────────────────────────────────────────────────────────┐
│ ProgID                       Connect  Disconnect  연결 상태      │
│ UpdateRate(ms)    선택 감시    표시 전체 감시    감시 중지         │
│ Rising Edge 태그    현재 Item 지정        수신/콜백/대기/Rising   │
├──────────────────────┬──────────────────────────────────────────┤
│ Browse / JSON 가져오기│ ItemID                        수동 추가  │
│ JSON 저장             │ DEVICE/CACHE   Read      Read 결과       │
│ 필터                  │ 자료형 / Write 값 / Write 허용 / Write  │
│ 표시 개수 / 전체 개수  ├──────────────────────────────────────────┤
│                      │ DataChanged 수신값 표                    │
│ 태그 목록             │ ItemID | Value | Quality | HRESULT       │
│                      │ Received | Event                          │
├──────────────────────┴──────────────────────────────────────────┤
│ 통신 로그  로그 지우기  로그 복사  환경 확인  ProgID  COM Test   │
│ □ DataChanged 로그 출력     태그 로그 필터 [               ]    │
│ 실시간 통신 로그 / 에러 / Read 결과 / DataChanged 상세           │
└─────────────────────────────────────────────────────────────────┘
```

## 2. 상단: 접속 및 감시 설정

| 항목 | 기능 |
|---|---|
| ProgID | OPC DA 서버의 로컬 COM ProgID. 기본값은 `Kepware.KEPServerEX.V6`. |
| Connect | 서버와 연결한다. 이 단계에서는 Browse 또는 감시 태그 등록을 자동 수행하지 않는다. |
| Disconnect | 감시 그룹, Read/Write 그룹, 서버 연결을 정리하고 목록과 감시 표를 초기화한다. |
| CONNECTED / DISCONNECTED | 프로그램의 현재 연결 상태. |
| UpdateRate (ms) | RefreshGroup의 요청 갱신 주기. 기본 1000ms. 로그에서 SDK가 보고한 적용값도 확인한다. 서버의 동작과 실제 통신 지연에 따라 반영 주기는 달라질 수 있다. |
| 선택 감시 | 왼쪽 목록에서 선택한 태그만 감시한다. Ctrl/Shift로 여러 태그 선택 가능. |
| 표시 전체 감시 | 왼쪽 필터에 의해 현재 보이는 태그 전부를 감시한다. 필터가 없으면 목록 전체를 등록한다. |
| 감시 중지 | 현재 RefreshGroup 및 감시 표/카운터를 정리한다. 서버 연결 및 개별 Read/Write는 유지한다. |
| Rising Edge 태그 | false → true 변화를 업무 이벤트로 확인할 Boolean 태그의 정확한 ItemID. |
| 현재 Item 지정 | 오른쪽 ItemID를 Rising Edge 태그 입력란에 복사한다. |

감시 버튼을 다시 누르면 이전 감시 그룹을 정리한 후 새 그룹을 만든다. UpdateRate 또는 Rising Edge 태그를 변경한 경우 감시를 다시 시작해야 반영된다. 단순 Connect나 Browse만으로는 DataChanged 감시가 시작되지 않는다.

### 상태 카운터

| 표시 | 의미 |
|---|---|
| 수신 | 감시 표/비즈니스에 전달된 태그 데이터 건수. 같은 태그가 여러 번 수신되면 여러 건으로 집계된다. |
| 콜백 | OPC SDK에서 DataChanged 콜백이 호출된 횟수. 한 콜백에 여러 태그가 포함될 수 있다. |
| 대기 | 콜백에서 수신했으나 UI에서 아직 처리하지 않은 태그 데이터 수. |
| 누락 | 수신 큐 상한(50,000건) 때문에 저장하지 못한 태그 데이터 수. |
| 미매핑 | ClientHandle과 ItemID의 매핑에 실패한 태그 데이터 수. |
| Rising | 지정한 태그에서 확인된 유효한 false → true 변화 횟수. |

예를 들어 콜백 1회에 태그 10개가 전달되고 모두 처리되면 콜백은 1, 수신은 10 증가한다. 콜백 수가 증가한다고 해서 반드시 매번 값 자체가 달라졌거나 통신 오류가 있다는 뜻은 아니다. 초기값, Quality 변화 등의 알림도 포함될 수 있다.

누락 또는 미매핑이 발생하면 신뢰할 수 없는 업무 이벤트를 방지하기 위해 Rising Edge 카운트를 중단하고 경고한다. 원인을 확인한 뒤 감시를 재시작한다.

## 3. 왼쪽: 태그 목록 관리

| 항목 | 기능 |
|---|---|
| Browse | 서버에서 ItemID 목록을 조회한다. 기존 후보 목록을 교체하며 이때 태그를 감시 그룹에 등록하지는 않는다. |
| JSON 가져오기 | 단순 ItemID 문자열 배열 또는 IOS/iodata IO 설정을 자동 판별하여 목록에 합친다. 중복 ItemID는 하나로 등록한다. |
| JSON 저장 | 현재 보유한 전체 후보 목록을 ItemID 문자열 배열로 저장한다. 왼쪽 필터에 숨겨진 태그도 포함된다. 원본 IOS 설정의 메타데이터는 저장하지 않는다. |
| 필터 | 목록을 ItemID 일부 문자열로 검색한다. 대소문자를 구분하지 않으며 서버 Browse를 다시 실행하지 않는다. |
| 표시 / 전체 | 필터를 적용한 표시 개수와 현재 보유한 전체 태그 개수. |
| 태그 목록 | 클릭한 태그의 ItemID를 오른쪽 입력란에 복사한다. |

목록 필터를 수정해도 이미 시작한 감시 그룹은 달라지지 않는다. 감시 대상을 바꾸려면 선택 또는 표시 전체 감시를 다시 실행한다.

### Browser를 사용하지 않는 경우

서버가 Browse를 지원하지 않거나 필요한 태그가 사전에 정의되어 있을 경우 정확한 ItemID를 직접 입력하거나 JSON을 가져온다. 접속할 때 목록을 초기화하므로 **Connect 이후** 가져온다.

예제(JSON 문자열 배열, 실제 설비 태그가 아닌 가상 이름):

```json
[
  "Channel1.Device1.TestBool",
  "Channel1.Device1.TestInt",
  "Channel1.Device1.TestString"
]
```

실제 서버에 존재하는 ItemID로 바꿔 사용한다.

### 둘째 형식: IOS / iodata IO 설정

별도 Browse 없이 여러 그룹이 포함된 IO 설정 파일도 가져올 수 있다. 아래는 가상의 테스트 태그로 작성한 구조 예시다. 생략된 속성은 실제 파일에 있어도 된다. 전체 샘플: [io-config.example.json](../io-config.example.json).

```json
{
  "IOS": [
    {
      "groupkey": "DEMO_GROUP_A",
      "iodata": [
        {
          "IOName": "DemoBoolean",
          "IOProperty": {
            "dataType": "Boolean",
            "readOnly": false,
            "indriver": {
              "name": "DEMO_DRIVER",
              "args": ["Channel1.Device1.TestBool", "", "", "", "", "", "", ""]
            }
          }
        }
      ]
    },
    {
      "groupkey": "DEMO_GROUP_B",
      "iodata": [
        {
          "IOName": "DemoText",
          "IOProperty": {
            "dataType": "String",
            "readOnly": true,
            "indriver": {
              "name": "DEMO_DRIVER",
              "args": ["Channel1.Device1.TestString", "", "", "", "", "", "", ""]
            }
          }
        }
      ]
    }
  ]
}
```

| JSON 필드 | 처리 방식 |
|---|---|
| IOS | 모든 그룹을 순회한다. |
| groupkey | 그룹 구분용. ItemID 접두어로 사용하지 않는다. |
| iodata | 각 그룹의 모든 IO 항목을 순회한다. |
| IOName | 업무용 논리 이름. OPC ItemID로 사용하지 않는다. |
| IOProperty.indriver.args[0] | 실제 OPC ItemID. 앞뒤 공백을 제거한 문자열을 후보 목록에 추가한다. |
| IOProperty.indriver.name | 드라이버 이름을 로그에 출력한다. 별도 서버 연결 또는 그룹별 필터를 자동 생성하지 않는다. |
| IOProperty.readOnly | true인 ItemID는 현재 연결에서 Write를 차단한다. 동일 주소가 여러 번 나오면 하나라도 true인 경우 차단한다. |
| 나머지 속성 | 원본 파일에서 읽기만 하며 initValue를 서버에 쓰거나 dataType을 자동 적용하지 않는다. |

가져오기 로그에서 그룹 수, 유효 IO 수, 고유 ItemID 수, 새 태그 수, 읽기 전용 및 잘못된/빈 항목 생략 건수를 확인할 수 있다. 잘못된 JSON 또는 유효 주소가 없는 파일은 오류를 출력하며 기존 목록을 유지한다. 여러 드라이버가 들어 있을 경우 경고가 표시되므로 현재 접속한 서버에 해당하는 태그만 시험한다.

JSON 저장은 단순 ItemID 배열로 내보낸다. 읽기 전용 등의 보호 정보까지 내보내는 기능은 아니다. 재연결 시 원본 IOS 파일을 다시 가져와야 해당 보호가 적용된다.

## 4. 오른쪽 상단: 개별 Read / Write

| 항목 | 기능 |
|---|---|
| ItemID | Read/Write할 정확한 ItemID. 왼쪽 목록이나 감시 표에서 선택하거나 직접 입력할 수 있다. |
| 수동 태그 추가 | 현재 ItemID를 태그 후보 목록에 추가한다. 실제 서버에 존재하는지 확인하려면 Read 또는 감시 등록을 실행한다. |
| DEVICE | 서버가 OPC_DS_DEVICE 방식으로 읽도록 요청한다. 실제 장치 접근/캐시 적용 방식은 서버와 드라이버 구현에 따라 달라진다. |
| CACHE | OPC_DS_CACHE 방식으로 서버가 보유한 캐시 값을 읽는다. 캐시 상태에 따라 이전 데이터일 수 있다. |
| Read | 선택한 소스에서 ItemID를 개별적으로 동기 Read한다. 감시 시작 없이도 실행 가능하다. |
| Read 결과 | 개별 Read에서 반환된 값, Quality, Item HRESULT. 감시 표의 DataChanged 값과 별도로 표시한다. |
| Write 자료형 | Boolean, Int16, UInt16, Int32, UInt32, Int64, UInt64, Single, Double, String, Byte, SByte 중 선택한다. |
| Write 값 | 선택한 자료형에 맞는 값을 입력한다. Boolean은 true/false/1/0, 실수 소수점은 '.' 사용. |
| Write 허용 | 오조작 방지용 체크박스. 연결 후 직접 체크해야 Write 버튼이 활성화된다. IOS 설정에서 readOnly=true로 가져온 주소는 체크해도 Write를 차단한다. |
| Write | 확인창에서 Yes를 선택하면 실제 OPC 서버에 Write 요청한다. |

Write 요청 반환값이 성공이어도 DEVICE Read 또는 Quick Client를 통해 실제 값이 반영됐는지 별도로 확인한다. 자동 Write 또는 MES 전송 기능은 없다.

## 5. 오른쪽 중앙: DataChanged 수신값 표

| 열 | 의미 |
|---|---|
| ItemID | 감시 그룹에 등록된 태그의 정확한 OPC ItemID. |
| Value | 마지막으로 처리된 콜백의 값. Dictionary 최신값과 함께 갱신된다. |
| Quality | 데이터 품질(Good/Uncertain/Bad 등). Waiting은 첫 수신을 기다리는 화면 표시다. |
| HRESULT | 개별 태그 결과 코드(16진수). 일반적으로 0x00000000은 S_OK, 실패는 HRESULT의 실패 여부로 판단한다. |
| Received | 클라이언트에서 OPC 콜백을 받은 로컬 시각(HH:mm:ss.fff). 장치 자체 타임스탬프는 아니다. |
| Event | Initial(첫 수신), Update(후속 수신), Rising Edge(지정 신호의 유효한 false → true). |

품질이 좋지 않거나 실패인 값은 표에서도 확인할 수 있다. 표는 태그마다 최신값만 남기는 화면이다. 수신 이력은 아래 상세 로그를 활용한다.

## 6. 하단: 통신 로그 및 진단

| 항목 | 기능 |
|---|---|
| 로그 지우기 | 통신 로그 창을 비운다. 감시나 수신 카운터는 유지된다. |
| 로그 복사 | 현재 로그 내용을 클립보드로 복사한다. |
| 환경 확인 | 실행 프로세스 x86/x64, CLR, STA/MTA, 실행 계정, 관리자 여부, DLL 경로/버전 등을 로그에 출력한다. |
| COM Test ProgID | COM 객체 생성 진단에 사용할 별도 로컬 ProgID. |
| COM Test | GetTypeFromProgID로 CLSID를 확인하고 Activator.CreateInstance로 로컬 COM 객체 생성을 검사한다. 이 테스트 성공이 실제 OPC 인터페이스 연결 성공을 보장하지는 않는다. |
| DataChanged 로그 출력 | 체크하면 초기값과 후속 DataChanged 수신 내용을 상세 로그에 출력한다. 기본값은 OFF. |
| 태그 로그 필터 | ItemID의 일부 문자열과 일치하는 상세 로그만 보여준다. 대소문자를 구분하지 않으며 빈칸이면 전체를 보여준다(출력량 제한 적용). |

### DataChanged 상세 로그 예시

```text
09:00:00.120  [DataChanged] Channel1.Device1.TestBool = False | Good (0x00C0) | 0x00000000 | Initial
09:00:03.410  [DataChanged] Channel1.Device1.TestBool = True | Good (0x00C0) | 0x00000000 | Rising Edge
09:00:04.420  [DataChanged] Channel1.Device1.TestBool = False | Good (0x00C0) | 0x00000000 | Update
```

표시 순서: 수신 시각 → ItemID → 값 → Quality → HRESULT → 이벤트 유형.

- 현재 감시 중에도 체크박스와 태그 로그 필터를 변경할 수 있다. 이후 처리되는 수신 데이터부터 적용되며 과거 로그는 재생하지 않는다.
- 예를 들어 `TestBool`을 입력하면 이름에 TestBool이 포함된 태그만 상세 출력한다.
- 왼쪽 태그 목록 필터와 하단 로그 필터는 서로 별개다.
- 상세 로그는 1초 단위로 최대 200줄을 표시하고 초과된 데이터 건수는 별도 요약 로그로 안내한다.
- 로그 출력 생략은 **실제 OPC 수신 누락이 아니다**. 상세 로그를 끄거나 필터링해도 감시 표, 수신 카운트 및 Rising Edge 처리에는 영향을 주지 않는다.
- 긴 값은 상세 로그에서만 512자까지 축약하고, 통신 로그 창은 최대 약 160,000자로 관리한다. 전체 수신 이력을 보존하는 파일 기록 기능은 아니다.
- 실제 수신 누락 여부는 상단의 누락·미매핑 수를 확인한다.

## 7. 권장 테스트 순서

### A. Browser 방식

1. KEPServerEX의 Simulator 프로젝트를 실행한다.
2. ProgID 입력 → Connect → 연결 로그 확인.
3. Browse → 태그 목록 확인 → 필터로 테스트 태그 검색.
4. 하나 이상 태그 선택 → UpdateRate 1000ms → 선택 감시.
5. DataChanged 로그 출력 체크 → 태그 로그 필터를 입력한다.
6. Quick Client에서 테스트 태그의 값을 변경하여 표와 로그를 대조한다.
7. DEVICE Read와 CACHE Read 결과를 비교한다.
8. 쓰기 권한이 있는 Simulator 태그에서만 Write → DEVICE Read 또는 Quick Client로 반영 여부 확인.

### B. 저장된 태그 목록 방식

1. Browser 방식에서 JSON 저장으로 ItemID 목록을 준비하거나, 저장된 IOS/iodata IO 설정 파일을 준비한다.
2. Disconnect 후 Connect.
3. Browse를 누르지 않고 JSON 가져오기 또는 수동 태그 추가.
4. 로그에서 가져온 그룹 수와 ItemID 건수를 확인하고 필요한 태그만 선택하여 감시한다. 초기값/후속 수신을 확인한다.
5. 개별 Read/Write도 Browser 방식과 동일하게 검증한다.

### C. Rising Edge

1. Boolean 테스트 태그를 ItemID에 지정하고 현재 Item 지정을 누른다.
2. 감시 시작(또는 재시작) 후 false 초기값을 확인한다.
3. Quick Client에서 true로 변경하면 Rising Edge로 집계된다.
4. true를 유지하면 중복 카운트하지 않는다. false → true 과정을 반복하면 다시 집계된다.
5. 최초 수신값이 true이거나 Bad/Uncertain에서 Good으로 돌아오는 경우 해당 수신만으로는 Rising Edge를 만들지 않는다.

### D. 대량 감시 / UpdateRate 비교

1. 먼저 소수 태그에서 1000ms 동작을 확인한다.
2. 100ms, 50ms 등으로 요청값을 변경하고 감시를 재시작한다.
3. SDK 적용값, 수신/콜백 수, 큐 대기, 누락/미매핑을 확인한다.
4. 감시 태그 수를 점차 늘린다. 1000개 이상은 대량 감시 확인창이 표시된다.
5. 상세 로그는 필요한 태그에만 필터를 적용하거나 끈 상태에서 비교한다. 감시 주기와 UI 타이머 주기는 별개다.

## 8. 참고 사항

- 이 프로그램은 학습 및 진단용이다. 데이터가 아주 짧게 바뀌었다가 복구되는 펄스의 포착이나 무손실 이벤트 기록, 자동 재연결, 실제 MES 업무 완료 처리를 보장하지 않는다.
- DLL 파일은 라이선스와 회사 보안 정책에 맞춰 준비한다. 실제 계정명, DLL 절대 경로, 설비 태그 및 통신 로그를 공개 저장소에 올리지 않는다.
- 실제 빌드 및 실행 검증에는 Windows, OPCDA.NET DLL, Classic Core Components, OPC DA 서버가 필요하다.
