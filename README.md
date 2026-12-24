# OpcDaTest — OPC-DA 통신 테스트 프로그램

OPCDA.NET 기반 OPC Classic Data Access 테스트용 WinForms 클라이언트. 실제 설비에 연결하기 전에 로컬 OPC DA 시뮬레이터에서 검증하기 위한 독립 예제다. 회사 소스, 설비 정보, 상용 DLL은 포함하지 않는다.

OPC-DA 개념과 드라이버 구조에 대한 자세한 설명은 [OPC-DA 실무 정리 문서](docs/OPC-DA_%EC%A0%95%EB%A6%AC.md)를 참고한다.

처음 사용할 때는 [화면 사용 설명서 (버튼/창/테스트 순서)](docs/ScreenGuide.md)를 참고한다.

## 실행 환경 / 준비

- Windows, Visual Studio 2019 또는 2022의 **.NET 데스크톱 개발** 워크로드
- .NET Framework **4.6.2 Developer Pack** (타깃 팩 포함), C# 6
- 사용 권한이 있는 Advosol **OpcDaNet.dll** (목표 버전 6.5.0.0) 및 해당 버전의 종속 DLL
- OPC DA 서버 (예: KEPServerEX V6 로컬 Simulator 프로젝트)
- OPC Foundation Classic Core Components: 클라이언트의 프로세스 비트수에 맞는 설치 필요. 64비트 Windows에서 x86/x64 모두 시험할 경우 두 아키텍처의 지원 구성 확인.

1. GitHub에서 **Code → Download ZIP**으로 다운로드 후 압축 해제한다.
2. `OpcDaTest/Lib/` 폴더에 기존에 사용 중인 `OpcDaNet.dll` 및 벤더가 요구하는 종속 DLL을 복사한다.
3. `OpcDaTest.sln`을 연다. 솔루션 구성은 **Debug | x64**, **Debug | x86**, **Debug | Any CPU**를 지원한다. 이전에 정상 연결된 클라이언트와 플랫폼을 일치시킨다.
4. 구성 관리자에서 OpcDaTest 프로젝트의 빌드 체크 여부, 시작 프로젝트 설정을 확인한다. 빌드 후 F5. 출력 폴더는 예를 들어 `OpcDaTest/bin/x64/Debug/`이다.

### 이전 연결 비교 테스트 기능도 포함

메인 화면의 **환경 확인 / COM Test / 로그 복사** 기능으로 이전 DaNet 연결 진단을 재현한다.
- 실제 프로세스 x86/x64, OS, CLR, STA/MTA, 실행 계정과 관리자 여부, DLL 경로/버전.
- 별도 로컬 ProgID 입력으로 CLSID 조회 및 COM 객체 생성 테스트. OPC 인터페이스 접속 성공과는 별개다.
- 연결 HRESULT/소요 시간, 내부 예외와 전체 스택 로그.
- 로그에는 계정명/경로/태그명 등이 들어갈 수 있으므로 회사 보안 정책에 따라 내부에서만 사용.

**OpcNetApi 비교 테스트:** `NetApiConnectionTest.sln`을 따로 연다. 기존 연결 비교 툴의 NetApi 프로젝트를 포함했다.
`NetApiTest/Lib/`에 `OpcNetApi.dll`, `OpcNetApi.Com.dll`, `OpcComRcw.dll` 및 해당 버전의 필수 종속 DLL을 복사하고 같은 플랫폼으로 빌드한다.
기본 연결 주소는 `opcda://localhost/Kepware.KEPServerEX.V6`이다.
NetApi 버전은 접속/해제 및 진단 전용이며, Browse/Read/Write/DataChanged는 메인 OpcDaNet 프로그램에서 시험한다.
두 솔루션을 분리했기 때문에 NetApi DLL이 없어도 메인 솔루션을 빌드할 수 있다.

DLL이 없으면 빌드 단계에서 명확한 오류가 발생하도록 구성했다. DLL은 Git에 포함하지 말 것. 외부 NuGet 패키지는 사용하지 않는다.

## 솔루션 선택과 빌드 확인

| 확인할 내용 | 솔루션 | 연결 입력값 |
| --- | --- | --- |
| 태그 조회, 개별 읽기·쓰기, 변경 감시 | [OpcDaTest.sln](OpcDaTest.sln) | 서버 ProgID |
| 다른 SDK로 접속 결과 비교 | [NetApiConnectionTest.sln](NetApiConnectionTest.sln) | opcda:// 형식의 URL |

Visual Studio 개발자 명령 프롬프트에서 저장소 루트로 이동해 필요한 솔루션을 빌드한다. 아래 예시는 Any CPU 기준이다. 실행 파일은 각각 `OpcDaTest/bin/AnyCPU/Debug/OpcDaTest.exe`와 `NetApiTest/bin/AnyCPU/Debug/NetApiTest.exe`다.

```bat
msbuild OpcDaTest.sln /t:Build /p:Configuration=Debug /p:Platform="Any CPU"
msbuild NetApiConnectionTest.sln /t:Build /p:Configuration=Debug /p:Platform="Any CPU"
```

처음에는 로컬 시뮬레이터에서 **환경 확인 → Connect → 테스트 태그 선택 → DEVICE Read → 감시 시작 → 감시 중지 → Disconnect** 순으로 확인한다. 이 과정에는 Write 권한이 필요 없다. 등록과 콜백 처리 방식은 [설계 문서](DESIGN.md)를 참조한다.

## 사용 방법

### 1. 연결과 Browse

- ProgID 예시: `Kepware.KEPServerEX.V6`.
- Connect 버튼 → 로그에서 HRESULT 및 접속 결과 확인. Read/Write 그룹은 첫 개별 Read/Write 시 생성하므로 연결만 독립적으로 검사할 수 있다.
- Browse 버튼 → 서버에 등록된 ItemID 후보 목록 조회 (DA 2.x flat browse).
- 필터 입력으로 목록을 좁힌다. 목록에서 클릭하면 오른쪽 ItemID에 복사된다.
- Browse 미지원 서버는 정확한 ItemID를 직접 입력 후 **수동 태그 추가**하거나 JSON 태그 목록을 가져온다.
- JSON 가져오기는 두 형식을 자동 구분한다. 단순 ItemID 배열은 [tags.example.json](tags.example.json), 여러 IO 그룹이 포함된 IOS/iodata 설정은 [io-config.example.json](io-config.example.json)을 참고한다.
- 배열이나 객체의 마지막 항목 뒤에 붙은 쉼표는 줄바꿈이나 공백이 있어도 가져올 때 자동으로 보정한다. 문자열 안의 쉼표와 원본 파일은 그대로 유지한다.
- JSON 가져오기 전에 **DeviceName**에 `Channel1.Device1`을 입력하면 `TestBool`이 `Channel1.Device1.TestBool`로 등록된다. 같은 접두사는 중복해서 붙이지 않는다. 다른 장치의 전체 주소가 들어 있는 파일은 입력란을 비우고 가져온다. 입력값 변경은 이미 등록한 태그에 영향을 주지 않는다.
- 목록, 감시 표, 선택한 ItemID와 Edge 입력란에는 장치 경로를 제외한 태그 이름만 표시한다. 같은 이름의 태그는 전체 주소로 필터링할 수 있다. 직접 입력할 때는 전체 주소를 사용하고, 쓰기 확인창에서는 대상 장치까지 확인한다. JSON 저장에는 전체 주소를 사용한다.
- IOS 설정의 실제 OPC ItemID는 모든 `IOS[].iodata[].IOProperty.indriver.args[0]`에서 추출한다. 그룹명이나 IOName을 앞에 붙이지 않는다. 빈 주소를 생략하고 중복 ItemID를 제거하며, readOnly=true로 가져온 주소는 현재 연결 동안 Write를 차단한다.
- 여러 설정 드라이버 이름이 있어도 하나의 현재 접속 서버에서 시험하므로 해당 서버의 태그만 선택한다. 여러 OPC 서버로 자동 분배하지 않는다. JSON 저장은 기존과 같이 ItemID 문자열 배열만 저장한다. 원본 IO 설정/메타데이터는 별도로 보관한다.

**목록을 저장하기 전에 확인할 점**

- Browse에 성공하면 현재 태그 목록을 조회 결과로 교체한다. 수동 추가한 목록을 보관하려면 먼저 JSON으로 저장한다.
- 필터는 화면에만 적용된다. 표시 목록 감시는 필터 결과를 사용하지만 JSON 저장은 전체 목록을 정렬해 내보낸다. 기본 파일명은 `tags.local.json`이다.
- 가져오기 한도는 33,554,432자다. 저장한 문자열 배열에는 읽기 전용 정보가 없다. 새 연결에서 보호 규칙을 다시 적용하려면 원본 IOS 설정을 가져온다.

### 2. 개별 Read

1. ItemID 선택 (또는 직접 입력).
2. DEVICE 또는 CACHE 선택 → Read.
3. 반환된 값, quality, 개별 Item HRESULT, 통신 시간을 확인한다.
4. Quick Client에서 테스트 태그 값을 변경한 후 Read를 실행해 값을 대조한다.
5. Read를 구독 없이도 사용할 수 있어야 한다. Read 결과는 DataChanged 표와 별도로 표시한다.

### 3. Write

- 타입에서 `WORD`를 선택하면 `UInt16`과 동일하게 0부터 65535까지의 10진 정수를 입력할 수 있다. 서버의 태그 타입과 주소 범위는 변경되지 않는다.
- 타입에서 `DWORD`를 선택하면 `UInt32`와 동일하게 0부터 4294967295까지의 10진 정수를 입력할 수 있다.

- 테스트용 읽기/쓰기 가능 태그만 사용한다. 실제 운영 설비에는 명시적인 승인 없이 쓰지 않는다.
- ItemID 선택 → 자료형 선택 → 값 입력 → Write 허용 체크 → Write → 확인창 Yes.
- Boolean은 true/false 또는 1/0을 허용한다. 실수는 소수점 '.'을 사용한다.
- HRESULT 0이 정상 반환되어도 DEVICE Read 또는 Quick Client로 실제 값이 반영되었는지 확인한다.
- 자동 Write/자동 ACK/MES 전송 기능은 없다.

### 4. DataChanged

- UpdateRate 기본값 1000ms. 목록에서 복수 선택(Ctrl/Shift) 후 **선택 감시**.
- **표시 전체 감시**는 필터에 의해 현재 화면에 보이는 후보를 전부 등록한다. 필터를 비우면 Browse 전체 등록과 유사하다.
- 1000개 이상 등록할 때는 확인창이 나온다. 처음에는 소수 태그로 시험한다.
- 감시 버튼을 다시 누르면 이전 RefreshGroup을 제거하고 새 그룹을 만든다.
- 로그의 요청 UpdateRate와 SDK가 보고한 적용값을 확인한다.
- 표에 값, quality, Item HRESULT, **콜백 수신 로컬 시간** 및 최초/후속 업데이트가 표시된다.
- 처음 접속 시 초기 데이터도 콜백으로 들어올 수 있다. 이후에는 값/quality 변화 등을 기준으로 알림을 받는다.
- 수신 수, COM 콜백 수, 큐 대기, 누락 및 미매핑 수를 표시한다. UI 표시 타이머(50ms)는 서버의 폴링 주기가 아니다.
- 통신 로그의 **DataChanged 로그 출력**을 체크하면 ItemID, Value, Quality, HRESULT, 수신 시각, 이벤트 유형을 확인할 수 있다. 기본값은 OFF이다.
- **태그 로그 필터**는 ItemID의 일부 문자열로 상세 로그만 필터링한다(대소문자 무시, 빈칸은 전체). 초당 최대 200줄로 제한하며 초과분은 생략 건수를 표시한다. 수신 카운트, 표, Rising Edge 처리에는 영향이 없다.
- 누락/미매핑 발생 시 업무 이벤트 카운트를 중단하고 경고한다. 감시 재시작 및 원인 확인이 필요하다.
- 감시 중지를 눌러도 접속 및 개별 Read/Write 기능은 유지된다.

### 5. Rising Edge 시험

1. Boolean 테스트 태그를 선택하고 **현재 Item 지정** 버튼을 눌러 Rising Edge 태그로 설정.
2. 감시 시작 (또는 재시작).
3. 시작 값을 false로 설정하고 초기값 수신을 확인.
4. Quick Client에서 true로 변경 → Rising Edge 기록 확인.
5. true를 유지해도 중복 카운트되지 않는다. false 수신 → true 수신 때 다시 카운트.
6. 최초 값이 true인 경우, Bad/Uncertain에서 Good으로 돌아온 경우에는 바로 Rising Edge로 처리하지 않는다.

이 기능은 학습용으로 하나의 Boolean 태그만 비교한다. 업무에서는 재접속 복구/작업 ID/ACK 등을 별도로 설계해야 한다.

## 문제 해결

| 증상 | 확인 순서 |
| --- | --- |
| 참조 DLL을 찾지 못함 | 선택한 솔루션의 Lib 경로와 파일명을 확인한다. 두 SDK는 서로 대체되지 않는다. |
| COM Test 성공 후 Connect 실패 | COM 생성과 OPC 접속은 별도 단계다. 실제 프로세스 비트수와 ProgID, 서버 실행 상태, HRESULT를 확인한다. |
| Read는 되지만 감시 표가 비어 있음 | 감시 대상과 필터, 등록 성공 개수, 실제 적용된 UpdateRate, 콜백 수를 확인한다. 개별 Read는 감시 표를 채우지 않는다. |
| 누락 또는 미매핑 수 증가 | 에지 횟수를 신뢰하지 말고 태그 수와 갱신 빈도를 줄여 감시를 재시작한다. 누락된 값이 복원되지는 않는다. |

## 파일 구조

```
OpcDaTest.sln               메인 테스트 솔루션
NetApiConnectionTest.sln    NetApi 연결 비교 전용 솔루션
NetApiTest/                 이전 NetApi 연결/진단 프로젝트
OpcDaTest/
  Program.cs                STA 시작점
  MainForm.cs               버튼 / 이벤트 / UI 로직
  MainForm.Designer.cs      WinForms Designer 화면
  OpcDaDriver.cs            Connect / Browse / Read / Write / RefreshGroup
  TagData.cs                공통 데이터 모델
  TagListImporter.cs        문자열 배열 / IOS 설정 파싱
  BusinessMonitor.cs        Dictionary 최신값 / Rising Edge
  Lib/                     사용자 제공 DLL
docs/
  OPC-DA_정리.md            OPC DA 구조, 통신 코드 해설
  ScreenGuide.md            화면/버튼별 사용 설명서
tags.example.json           수동 등록 예제 (가상의 ItemID)
io-config.example.json      IOS/iodata 설정 예제 (가상의 ItemID)
```

## 검증 상태와 제한

- 이 소스는 공개 OPCDA.NET 레퍼런스와 확인된 API 호출 구조를 바탕으로 작성했다.
- Windows에서 Visual Studio 2022 MSBuild와 로컬 참조 DLL로 두 솔루션의 Debug / Any CPU 빌드를 확인했다. 이 결과는 x86 및 x64 개별 빌드, COM 등록, 실제 서버 접속이나 태그 송수신을 보증하지 않는다.
- OPC 호출은 단순한 구조를 위해 STA UI 스레드에서 동기 실행한다. 서버 응답이 느리거나 수천 개 등록 시 UI가 대기할 수 있다. 생산 프로그램에서는 STA 작업자 스레드와 재연결/타임아웃 전략을 별도로 설계한다.
- 데이터 콜백은 수신 큐에 저장하고 UI 타이머가 처리하여 COM 호출 및 UI 접근을 분리했다. 테스트 용도이므로 큐 최대 50,000개를 제한하며, 이 제한 이후 누락이 발생할 수 있다. 이 툴을 무손실 설비 이벤트 기록이나 실제 제어 로직으로 사용하지 않는다.
- 하나의 감시 그룹으로 UpdateRate를 비교한다. 여러 그룹을 동시에 관리하는 생산용 구조나 자동 재연결, DCOM 원격 보안 설정, MES 프로토콜은 구현하지 않았다.
- Browse 반환값은 후보 목록이며 서버 구현에 따라 모든 ItemID가 아닐 수 있다. 정확한 ItemID는 설비 태그 리스트와 대조한다.
- 참조 문서: [Advosol OPCDA.NET 레퍼런스](https://www.advosol.com/Manuals/OpcDaNet/topic6.html), [RefreshGroup 생성자](https://www.advosol.com/manuals/opcdanet/topic585.html), [BrowseOPCItemIDs](https://www.advosol.com/Manuals/OpcDaNet/topic505.html), [OPC DA 2.05 사양](https://www.advosol.com/OpcSpecs/opcda205_cust.pdf), [KEPServer OPC DA 옵션](https://www.ptc.com/help/kepware/kepware_server/en/kepware/server/opc-compliance-options.html).
