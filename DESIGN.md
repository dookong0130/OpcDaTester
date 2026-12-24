# OPC DA 테스트 프로그램 설계

로컬 시뮬레이터에서 OPC DA 연결, 단일 태그 접근, 구독 콜백을 단계별로 구분해 검증한다. 아래는 현재 구현을 기준으로 한 설명이다. 설치와 시험 순서는 [README](README.md), 화면 구성은 [화면 안내](docs/ScreenGuide.md)를 참조한다.

## 솔루션과 책임

| 구성 요소 | 역할 |
| --- | --- |
| [MainForm](OpcDaTest/MainForm.cs) | STA 화면에서 연결, 목록 관리, 쓰기 승인, 감시 타이머, 표와 로그를 관리한다. |
| [OpcDaDriver](OpcDaTest/OpcDaDriver.cs) | OPCDA.NET 서버 연결, 평면 Browse, 동기 입출력 그룹과 감시 그룹의 수명을 관리한다. |
| [TagListImporter](OpcDaTest/TagListImporter.cs) | JSON에서 전체 ItemID와 읽기 전용 주소를 추출한다. |
| [TagData](OpcDaTest/TagData.cs) | 전체 주소 Name, 값 Value, HRESULT Error, 품질 Quality, 수신 시각 ReceivedAt, 출처 Source를 전달한다. |
| [BusinessMonitor](OpcDaTest/BusinessMonitor.cs) | ItemID별 최신값을 보관하고 지정 태그의 상승 에지를 계산한다. |
| [NetApiTest의 Backend](NetApiTest/Backend.cs) | 별도 실행 파일에서 Opc.Da.Server에 URL로 접속해 IsConnected를 확인하고 연결을 해제한다. 메인 드라이버와 세션을 공유하지 않는다. |

## 연결과 개별 입출력

1. Connect는 ProgID로 서버에 접속한다. 첫 개별 Read 또는 Write에서 SyncIOGroup을 생성하므로 접속 오류와 그룹 생성 오류를 구분할 수 있다.
2. Browse는 현재 목록을 교체한다. 수동 추가와 JSON 가져오기는 목록에 합친다. 등록할 때는 선택 항목 또는 필터를 통과한 표시 목록의 전체 주소를 사용한다.
3. Read는 DEVICE 또는 CACHE를 선택해 단일 결과를 표시한다. 감시와 독립적이므로 Read만으로 상승 에지를 집계하지 않는다.
4. Write는 허용 체크, 읽기 전용 주소 검사, 값 변환, 대상 확인을 거쳐 실행한다. 사용자 확인은 서버 권한이나 실제 값 반영을 보장하지 않는다.
5. 감시 중지는 감시 그룹과 표시 상태만 정리한다. Disconnect는 감시, 동기 입출력 그룹과 서버 연결을 정리한다.

## 구독과 UI 사이의 데이터 흐름

`RefreshGroup → Enqueue → WatchSession.Queue → DrainChanges → DataChanged → MainForm → BusinessMonitor`

- StartWatch는 이전 감시를 중지하고 새 세션에 태그를 등록한다. 일부 등록이 실패할 수 있으므로 요청 수와 성공 수를 구분한다. 등록 성공이 0개면 감시를 시작할 수 없다.
- 콜백은 ClientHandle, 값, 오류, 품질과 시각을 RawChange에 담아 세션별 ConcurrentQueue에 넣는다. 대기 항목이 50,000개를 넘으면 초과 항목을 버리고 누락을 집계한다.
- UI 타이머는 50ms마다 DrainChanges(1000)을 호출한다. STA 스레드에서 핸들을 ItemID로 변환하고 매핑된 결과를 TagData 배열로 전달한다. 이 주기는 서버 UpdateRate와 독립적이다.
- Good 판정 조건은 `Error >= 0 && (Quality & 0xC0) == 0xC0`이다. 지정한 태그의 이전 값과 현재 값이 모두 Good인 Boolean이고 false에서 true로 바뀔 때만 집계한다. 최초 값이나 품질 복구 직후의 true는 제외한다.
- 누락 또는 미매핑이 있으면 HasWatchLoss가 참이 된다. 최신값은 계속 갱신하지만 해당 감시 세션의 에지 집계는 막는다. 상세 로그의 초당 200줄 출력 제한은 이 손실 판정과 별개다.

## 설정 파일과 데이터 보존

[문자열 배열](tags.example.json)은 주소 목록만, [IOS 예제](io-config.example.json)는 `IOS[].iodata[].IOProperty.indriver.args[0]`의 주소와 읽기 전용 정보를 가져온다. 내보내기는 필터와 무관하게 전체 주소를 정렬한 배열만 생성한다. 원본 설정을 덮어쓰면 부가 정보가 사라질 수 있다.

## 태그 가져오기 및 쓰기 설계

### 확정 사항

마지막 항목 뒤에 쉼표가 있는 JSON도 가져올 수 있도록 한다. 단순 ItemID 배열과 중첩된 IOS/iodata 설정에 같은 규칙을 적용한다.

### 처리 흐름

1. TagListImporter.Parse는 역직렬화 전에 문자열 경계와 이스케이프 문자를 확인한다.
2. 마지막 값 뒤의 쉼표와 닫는 괄호 사이에 공백이나 줄바꿈만 있으면 메모리에서 해당 쉼표를 공백으로 바꾼다. 원본 파일과 오류 위치를 보존한다.
3. 나머지 문법 검사는 기존 JSON 파서에 맡긴다. ItemID 추출, 중복 제거 및 읽기 전용 태그 보호 방식은 유지한다.

### JSON 가져오기 시 장치 경로 적용

태그 이름만 있는 파일을 사용할 수 있도록 화면의 DeviceName을 가져오기 시점에만 적용한다. 입력값의 앞뒤 공백과 끝의 마침표를 제거한 뒤 값이 있으면 두 JSON 형식 모두에서 장치 경로와 태그를 마침표로 연결한다. 대소문자까지 같은 접두사가 이미 있으면 원래 주소를 사용한다.

빈 태그는 건너뛰고 최종 주소를 기준으로 중복 제거와 읽기 전용 보호를 처리한다. 기존 목록, Browse 결과, 수동 입력 및 원본 파일은 변경하지 않는다.

### 표시 이름과 통신 주소 분리

가져올 때 전체 ItemID를 키로 표시 이름을 보관한다. 지정한 DeviceName과 구분점만 제외하므로 태그 내부의 점은 유지된다. 목록과 감시 표는 표시 형식만 바꾸고, 데이터 수신 및 상승 에지 로그에도 표시 이름을 사용한다.

선택한 ItemID와 Edge 입력란은 전체 주소를 별도로 기억한다. 직접 편집하면 이전 선택을 해제한다. 같은 이름의 다른 장치로 쓰는 실수를 줄이기 위해 쓰기 확인창에는 전체 주소를 표시한다.

### WORD 및 DWORD 쓰기

PLC에서 사용하는 WORD와 DWORD를 Write 타입 목록에 제공한다. WORD는 UInt16, DWORD는 UInt32와 같은 변환 경로를 사용한다. 선택한 타입은 클라이언트가 전달하는 값의 자료형만 결정한다.

## 구현 한계와 설계 이력

- 현재 한 서버에 한 감시 그룹을 사용한다. 동기 COM 호출이 지연되면 화면과 큐 처리가 함께 늦어질 수 있다. 자동 재접속, 누락 복구, 다중 그룹 및 실제 설비 제어는 구현 범위에 포함되지 않는다.
- 기존에 확정한 JSON 끝 쉼표 처리, 장치 경로 결합, 표시명 분리와 WORD 및 DWORD 변환을 유지했다. 이번 문서 보완에서는 연결 비교 도구와 구독 처리 구조, 손실 시 집계 중단 조건을 추가로 기록했다.
