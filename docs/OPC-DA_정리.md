# OPC-DA 통신 실무 정리

## 1. 시스템 구조

```text
설비(PLC 또는 설비 프로그램)
    ↕
OPC DA Server (KEPServerEX 등의 COM 서버)
    ↕
Driver (OPCDA.NET)
    ↕
Client / Business (설비별 업무 처리)
    ↕
MES
```

OPC DA는 Windows COM/DCOM 기반이다. OPC UA의 세션/인증서 및 PublishingInterval/SamplingInterval 설정과 동일하게 이해하면 안 된다. DA의 주요 감시 설정은 그룹 UpdateRate이며 실제 스캔 및 반환 주기는 OPC 서버의 정책과 설비 통신 상태의 영향을 받는다.

## 2. 연결 이슈 및 확인

```csharp
OpcServer server = new OpcServer();
int hr = server.Connect("Kepware.KEPServerEX.V6");
```

- HRESULT 0(S_OK): 성공. 음수: 실패. 양수 성공 계열에도 부분 실패 등 추가 확인이 필요한 상태가 있다.
- COM 객체 생성 성공만으로 OPC 인터페이스 접근 성공이 보장되지 않는다.
- 0x80040154: COM 클래스 미등록 또는 비트수별 등록/필요 구성 요소 문제를 확인.
- BadImageFormatException: 참조 DLL 및 종속성의 x86/x64 호환성 확인.
- 현재 검토한 사례는 Core Components 설치 및 플랫폼 확인 후 연결에 성공했음. 모든 현장에서 같은 원인이라고 단정하지 않는다.

## 3. Browse와 태그 직접 등록

- Browse 이용: 서버에서 조회 가능한 태그 후보를 얻은 후 클라이언트가 사용할 ItemID를 선정하고 등록.
- 직접 등록: JSON/설정 파일 등으로 알려진 ItemID를 전달. Browse 기능은 OPC DA 2.05에서 선택 사항이므로 직접 등록 경로도 필요할 수 있다.
- 신규 태그를 서버에 추가했다고 해서 기존 감시 그룹에 자동 등록되는 것은 아니다. 재조회/재등록 로직이 있거나 직접 등록해야 한다.
- 업체별 ItemID 전체 경로를 확보하고 등록 결과로 유효 여부를 확인한다.

검토한 설계의 차이:

| 항목 | 설정 기반 방식 | Browser 기반 방식 |
|---|---|---|
| 등록 대상 | JSON 등에 정의한 태그 | 조회된 태그 전체 또는 필터링 |
| 장점 | 명시적인 인터페이스, Browse 불필요 | 설정 부담 감소, 태그 탐색 |
| 주의점 | 설정 변경 및 정확한 경로 관리 | 전체 등록의 부하, Browse 지원/경로 확인 |

## 4. 그룹 역할

```text
OpcServer
 ├─ SyncIOGroup      → Read / Write
 └─ RefreshGroup     → DataChanged
```

SyncIOGroup은 단일 태그의 동기 Read/Write를 편하게 처리하는 래퍼다. 명시적으로 Add하여 태그를 등록하거나 Read/Write 시 SDK의 내부 등록을 이용할 수 있다. 생산용 다량 일괄 읽기는 별도 설계가 필요하다.

RefreshGroup은 감시 그룹이다. 아래부터는 OPCDA.NET의 API 사용 예이며 오류 처리나 정리는 실제 코드에서 추가해야 한다.

```csharp
SyncIOGroup rw = new SyncIOGroup(server);
RefreshGroup watch = new RefreshGroup(
    server, new DataChangeEventHandler(OnDataChanged), 1000);
int addResult = watch.Add("Channel1.Device1.TestTag");
```

한 Group에 동일한 UpdateRate를 적용한다. 예시로 그룹명을 Dictionary 키로 관리하는 설계에서 모든 키가 같으면 모든 감시 태그가 한 그룹에 모인다. 빈 문자열도 유효한 Dictionary 키다.

## 5. Read

구독의 마지막 데이터를 읽어 오는 것과 실제 Read 요청을 구분한다.

```csharp
OPCItemState result;
bool isCache = false;
OPCDATASOURCE source = isCache
    ? OPCDATASOURCE.OPC_DS_CACHE
    : OPCDATASOURCE.OPC_DS_DEVICE;

int hr = rw.Read(source, itemId, out result);

// hr 및 result.Error, Quality를 확인한 후 사용
object value = result.DataValue;
```

- CACHE: OPC 서버가 보유한 캐시.
- DEVICE: 장치 데이터 조회를 서버에 요청. 구체적인 실제 장치 접근은 서버 구현에 따름.
- 클라이언트 자체 Dictionary와 서버 CACHE는 서로 다른 층이다.
- Read 전에 무조건 Thread.Sleep(1000) 하는 것은 최신성 보장이 아니며 응답만 지연시킨다.
- ReadTag가 이미 DataValue(object)를 반환하는 Manager 구조라면 그 값을 Data.Value에 담아 기존 호출부를 유지할 수 있다. 단, 실패/quality는 유실하지 않도록 관리해야 한다.

## 6. Write

```csharp
int hr = rw.Write(itemId, true);
```

태그의 쓰기 권한과 자료형을 확인한다. Write의 성공 응답과 실제 값 반영을 구분하여 별도 Read로 검증한다.

## 7. DataChanged 전달

```text
RefreshGroup.Add(ItemID)
 → OPC Server 초기값 / 후속 변경 알림
 → DataChangeEventHandler(sender, e)
 → e.sts (OPCItemState 배열)
 → state.HandleClient -> FindClientHandle -> ItemID
 → state.DataValue / state.Error / state.Quality 확인
 → 공통 TagData[] 이벤트
 → Business의 Dictionary
```

한 콜백은 여러 태그의 업데이트를 포함할 수 있다. 초기값도 올라오며 그 이후 항상 전체 태그가 올라오는 것은 아니다. 임시 배열은 최신값 전체를 관리하는 Dictionary와 다르다.

Quality는 OPC DA의 Good/Uncertain/Bad 상태를 확인한다. 잘못된 quality를 정상 데이터로 MES에 전달하지 않는다. 기존 마지막 정상값은 최신 값으로 확정할 수 없다는 사실을 별도로 표현하거나 Bad 상태로 갱신해야 한다.

중요: Advosol의 공개 매뉴얼에서는 `RefreshGroup(OpcServer, DataChangeEventHandler, int)` 생성자를 사용하면 내부 캐시 갱신 핸들러 대신 지정한 사용자 핸들러가 사용된다고 설명한다. 따라서 해당 생성자를 사용하면서 RefreshGroup 자체 캐시가 자동 갱신된다고 가정하지 않는다. 이 예제 역시 직접 콜백을 처리한다. 정확한 버전별 동작은 실제 SDK를 확인한다.

## 8. Group UpdateRate

1000ms는 클라이언트 요청값이며 서버가 다른 지원 값으로 조정할 수 있다. 실제 수정값은 그룹의 UpdateRate를 조회해 확인한다. UpdateRate 자체는 정상 통신에서 가능한 콜백 주기를 의미하며 총 응답시간의 상한이나 모든 값 변경의 무손실 전달을 의미하지 않는다.

| 예시 그룹 | 요청 UpdateRate | 용도 |
|---|---:|---|
| Fast | 50ms | Request / Complete / ACK |
| Normal | 100ms | 주요 설비 상태 |
| Slow | 1000ms | 일반 모니터링 |

위 값은 예시이며 실제 서버/설비의 처리 능력 및 인터페이스 사양에 따라 결정한다. 5000개 테스트 태그를 모두 50ms로 요청할 때에는 CPU/메모리/응답/누락을 함께 확인한다. 모든 태그 수 × 요청 빈도는 실제 설비 읽기나 네트워크 횟수와 동일하지 않다.

## 9. MES 연동에서 다음에 볼 내용

- 드라이버는 통신 및 공통 데이터 전달에 집중한다.
- Business는 필요한 태그의 최신값, 초기값 도착 여부와 Quality를 관리한다.
- Rising Edge는 이전 정상 Boolean 값 false에서 현재 정상 true인 경우에만 감지한다.
- 최초 수신 true, 재연결 후 수신 true, quality 복구는 미처리 작업인지 직접 확인하는 복구 절차가 필요하다.
- 짧게 ON/OFF 되는 펄스는 감지되지 않을 수 있으므로 Request/ACK 유지 방식 및 작업 식별자, 중복 MES 전송 방지 등을 확인한다.
- 이벤트 수신 스레드에서 긴 MES 통신을 수행하지 말고 업무 큐와 처리 스레드를 별도로 구성한다.
- 설비 업체로부터 태그 목록/자료형/권한/브라우저 지원 여부/권장 감시 설정 및 핸드셰이크 사양을 받는다.

## 10. 공개 레퍼런스

- [OPC DA 2.05 사양](https://www.advosol.com/OpcSpecs/opcda205_cust.pdf)
- [OPCDA.NET Read 예제](https://www.advosol.com/Manuals/OpcDaNet/topic6.html)
- [SyncIOGroup](https://www.advosol.com/manuals/opcdanet/topic688.html)
- [RefreshGroup 생성자](https://www.advosol.com/manuals/opcdanet/topic585.html)
- [KEPServer OPC DA 옵션](https://www.ptc.com/help/kepware/kepware_server/en/kepware/server/opc-compliance-options.html)
