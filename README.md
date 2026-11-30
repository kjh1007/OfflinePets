# OfflinePets v0.2.0

Windows 전용, 오프라인 데스크톱 마스코트 WPF 프로젝트입니다. 별도 Chromium, WebView, LLM, 육성 시스템, 플러그인 호스트를 사용하지 않습니다. 기본 캐릭터로 사용자가 제공한 Retriever를 포함합니다. OpenPets의 기본 9개 스프라이트 행 규격을 참고해 새로 작성한 엔진이며 eSheep/OpenPets 실행 코드를 가져오지 않았습니다.

## 시작하기

- Windows 10/11 x64 또는 ARM64
- Visual Studio 2022 (17.8 이상) + **.NET 데스크톱 개발** 워크로드 + .NET 8 SDK
- `OfflinePets.sln` 열고 시작 프로젝트를 `OfflinePets`로 선택한 다음 F5. 처음에는 리트리버 한 마리가 나타납니다. Windows 방화벽/관리자 권한 변경은 필요 없습니다.
- 트레이 아이콘 더블클릭: 관리 화면. 우클릭: 관리, 추가, 모두 멈춤/재개, 숨김/표시, 종료.
- 펫 좌클릭: 인사. 드래그: 위치 이동 후 중력 낙하. 우클릭: 개별 행동, 복제, 멈춤, 제거.
- 관리 화면: 같은 펫을 여러 마리 추가하거나 외부 펫 가져오기, 개별 이름/크기/정지, 공통 속도·창 위에서 놀기·펫끼리 인사·항상 위에 표시.

## 빌드 / 배포

Visual Studio에서 Release 빌드하거나 PowerShell에서 아래 명령을 실행합니다.

```powershell
dotnet build .\OfflinePets.sln -c Release
.\SmokeTest.ps1
.\Publish.ps1
```

PowerShell 실행 정책으로 스크립트가 차단되면 정책을 변경하지 않고 아래 명령을 직접 실행할 수 있습니다.

```powershell
dotnet publish .\OfflinePets\OfflinePets.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:PublishTrimmed=false -o .\publish\win-x64
```

`publish\win-x64\OfflinePets.exe`가 배포 대상입니다. 자체 포함 단일 파일이므로 정상적으로 publish된 경우 대상 PC에 별도의 .NET 설치가 필요 없습니다. 단, .NET 자체 포함 런타임 크기가 포함되며 런타임 네이티브 구성 요소는 실행 시 임시 경로에 추출될 수 있습니다. ARM64는 `Publish.ps1 -Runtime win-arm64`. 빌드 시 SDK/runtime pack이 설치되어 있지 않으면 복원 단계에서 Microsoft NuGet 접근이 필요할 수 있습니다. 펫 관리 창의 **업데이트 확인** 버튼을 누르면 GitHub의 최신 정식 Release를 조회합니다. 새 버전을 승인하면 현재 아키텍처용 EXE의 SHA-256을 확인한 뒤 같은 위치에 설치하고 다시 시작합니다. 실행파일을 쓰기 가능한 폴더에 보관하세요. GitHub Actions는 push와 PR에서 Windows x64·ARM64 빌드 및 자체 검사를 수행하고, 프로젝트 버전과 같은 v태그를 push하면 두 실행파일을 Release에 게시합니다.

## 캐릭터 가져오기

기존 폴더의 `pet.json`을 선택합니다. 파일 예시는 `OfflinePets/Assets/`에 있습니다.

```json
{
  "id": "my-pet",
  "displayName": "My Pet",
  "description": "My desktop pet.",
  "spritesheetPath": "spritesheet.webp"
}
```

- 기본 V1: 1536 × 1872, 8열 × 9행, 프레임 192 × 208.
- V2: `"spriteVersionNumber": 2`가 명시된 1536 × 2288, 8열 × 11행. 공통 9개 행만 재생합니다. 추가 gaze/neutral pose, wardrobe, activities, SVG, 사용자 정의 모션 규격, OpenPets 플러그인은 지원하지 않습니다.
- 원본 WebP를 Windows WIC에서 디코딩할 수 있는 경우 바로 가져옵니다. 시스템에 WebP 디코더가 없으면 `tools/Convert-WebP.html`을 브라우저에서 로컬 파일로 열어 원본을 PNG로 변환한 후 `spritesheet.png`를 원본과 같은 폴더에 저장하고 가져오기를 다시 실행하세요. 이 변환 페이지에 외부 스크립트/네트워크 호출은 없습니다. 기본 Retriever는 PNG도 내장되어 코덱이 없어도 표시됩니다. PNG가 있으면 이를 우선 표시하며 사용자가 원본과 동일한 이미지로 변환해야 합니다.
- 안전한 ASCII 소문자 ID만 허용, 최대 64자. `retriever`, `builtin` 예약. 이미지 최대 24 MiB, JSON 최대 128 KiB, 규격 크기 및 정적 WebP 헤더 검사. SVG, ZIP, 외부 URL, 심볼릭 링크 및 네트워크 드라이브를 가져오는 기능은 제공하지 않습니다.
- 가져온 펫은 `%LOCALAPPDATA%\OfflinePets\Pets\<id>`에 복사합니다. 동일 ID는 덮어쓰지 않습니다. 화면에서 제거해도 패키지는 보존되므로 관리 화면에서 다시 추가할 수 있습니다. 패키지 자체 삭제는 앱 종료 후 해당 폴더를 수동 제거하면 됩니다.

## 애니메이션

OpenPets 원본 `packages/pet-format/src/sprite-layout.ts`, `animation.ts`의 공통 레이아웃 및 재생 시간을 기준으로 재해석했습니다.

| 행 (0부터) | 원본 상태 | 프레임 수 | 1회 재생(ms) | OfflinePets 자율 행동 |
|---:|---|---:|---:|---|
| 0 | idle | 6 | 5500 | 휴식 |
| 1 | running-right | 8 | 1060 | 우측 이동 |
| 2 | running-left | 8 | 1060 | 좌측 이동 |
| 3 | waving | 4 | 700 | 인사 / 근처 펫과 인사 |
| 4 | jumping | 5 | 840 | 점프 / 낙하 |
| 5 | failed | 8 | 1220 | 시무룩한 표정 |
| 6 | waiting | 6 | 1010 | 기다리기 / 눕기 |
| 7 | running | 6 | 820 | 제자리 놀이 |
| 8 | review | 6 | 1030 | 생각하는 동작 |

이미지마다 원본 동작의 표현은 다릅니다. 별도 수면/벽타기 그림이 없어 수면 전용이나 벽타기 동작은 만들지 않았습니다. 각 펫은 개별 상태/시간/방향/위치를 가지며 다음 행동을 확률적으로 고릅니다. 창 위 착지와 창 이동에 따른 낙하, 모니터 작업 영역 경계 반전, 근접 인사(12초 쿨다운)를 구현했습니다. 실제 윈도우 경계는 Windows API가 반환하는 사각형을 사용하므로 둥근 모서리·복잡한 가려짐·가상 데스크톱은 완전히 재현하지 않습니다. 펫끼리 몸이 겹치지 않도록 하는 충돌 물리는 없고 근접 인사만 있습니다. 자동 이동은 현재 모니터 작업 영역 안에서만 수행하며 드래그로 다른 모니터로 옮길 수 있습니다.

## 설계와 보안

- 한 WPF 프로세스에서 투명 창 여러 개 관리. 기본 최대 12마리. 펫 수에 따라 Renderer 프로세스가 추가되지 않습니다.
- `PetPackage`: 패키지별 1회 디코딩/프레임 생성, frozen `BitmapSource` 공유. 마지막 펫 제거 시 패키지 캐시 참조 제거.
- `PetManager`: 이동 중 WPF 렌더링 주기에 위치 갱신, 정지 동작 시 다음 프레임/행동 시점에 맞춰 최대 500ms; 모두 숨김 또는 모두 정지 시 위치·애니메이션 갱신 중단. Windows 창 위치 스캔은 활성 상태 + 옵션 켜짐일 때 약 500ms 간격, 최대 256개 창. 펫 간 인사는 최대 12마리의 쌍 검사. 이전 좌표와 프레임이 동일하면 변경 호출 생략.
- `DesktopWorld`: Windows 창 위치/가시 여부/작업 영역만 조회. 창 제목·내용·화면 캡처·키 입력 수집 없음. 드래그 중에만 마우스 좌표 사용(초기 배치에서도 현재 커서 위치 사용).
- `PetInstance`: 펫별 행동 상태와 물리 처리. 바닥에 닿으면 물리 연산 중지. 정지 상태에서는 지지면 확인과 애니메이션 스케줄만 처리.
- `PetWindow`: 투명 WPF 창. 드래그 이벤트, 메뉴, 이미지 참조 해제. Topmost는 설정 변경 시에만 적용.
- `Settings`: `%LOCALAPPDATA%\OfflinePets\settings.json`. 위치/크기/이름/개별 정지 및 공통 설정 저장. 종료·사용자 설정 변경 시 저장. 주기적 디스크 기록 없음.
- 로컬 세션 Mutex로 중복 실행 방지. 외부 플러그인, 네트워크 통신, 업데이트, 외부 NuGet 패키지, 관리자 권한 없음. Windows/WPF 이미지 디코더와 OS는 신뢰 경계에 포함되며, 악성 이미지에 대한 완전한 안전성을 보장하지는 않습니다.

## 검증 범위 및 테스트

이번 작업 환경은 Linux이며 .NET SDK 및 Windows WPF 런타임이 없어 **컴파일/실행/CPU 및 메모리 실측을 하지 못했습니다.** 소스와 XAML/XML 구조, 제공된 스프라이트 규격 및 프레임 데이터는 확인했습니다. `SmokeTest.ps1`는 Windows에서 Debug 빌드 후 `--self-test`로 내장 데이터, 57개 프레임 크기/알파/freeze, ID 검증, 기본 바닥 착지 계산을 확인합니다. UI 테스트는 별도입니다.

Windows에서 다음 순서로 확인하세요.

1. F5로 기본 펫 표시, 트레이 메뉴, 종료 시 프로세스 소멸.
2. 동일 캐릭터를 3마리 이상 추가, 각각 독립 이동/인사, 개별 정지/크기 변경, 제거.
3. 작은 메모장 창 위로 드래그해서 떨어뜨린 뒤 착지 확인. 창을 이동/최소화하면 펫이 바닥으로 떨어지는지 확인.
4. 다중 모니터 및 서로 다른 DPI에서 드래그, 모니터 연결/해제 시 작업 영역 복귀.
5. 전체 숨김/정지 시 CPU 비교, 다시 표시/재개. 1/3/6마리 상태에서 5분 이상 평균 CPU, private working set, GDI/USER handles 측정. 반복 추가/제거 후 장시간 수치가 계속 증가하지 않는지 확인.
6. 종료 후 재실행하여 설정/위치 복원. 손상 파일·잘못된 크기·WebP 코덱 없는 환경에서 가져오기 실패 안내 확인.

실제 WPF의 투명 창 렌더링 비용 및 OS별 DPI/창 상호작용은 실측 전까지 보장하지 않습니다. 펫 수가 늘면 창과 렌더링 비용이 증가합니다. 배포 전 위 테스트를 권장합니다.

## 출처 / 리소스

제공된 `pet.json`, `spritesheet.webp`를 예시 캐릭터로 사용하고 PNG 및 ICO를 로컬 변환했습니다. OpenPets의 공개 스프라이트 규격(`openpets-main.zip`의 해당 파일)과 동작 이름·프레임 시간을 참고했습니다. 코드 자체는 새로 작성했으며, eSheep 소스를 복사하거나 실행하지 않았습니다. 캐릭터 이미지의 재배포 권리는 확인하지 않았으므로 외부 배포 전에 권리 확인이 필요합니다.
## 2026-11-26 안정화 및 다중 모니터 이동

| 항목 | 원인과 변경 파일 | 확인 방법 |
|---|---|---|
| ISSUE-001 배포 경고 | 기존 빌드 EXE의 Authenticode 상태는 NotSigned였다. 기존 Publish.ps1에는 서명 단계가 없었다. 인증서 지문과 타임스탬프 서버를 지정하면 새 스크립트가 게시 후 SignTool로 SHA-256 서명과 검증을 수행한다. | Windows SDK 개발자 셸에서 Publish.ps1에 -CertificateThumbprint와 -TimestampServer를 전달한다. 배포본의 Get-AuthenticodeSignature 결과와 실제 경고 문구를 확인한다. 인증서가 없어 실서명은 미검증이다. |
| ISSUE-002 항상 위 | PetWindow.cs에서 주기적으로 WPF 설정과 실제 HWND 스타일을 대조해 차이가 있을 때만 활성화 없이 복원한다. 사용자 보고 당시 어떤 창이 스타일을 바꿨는지는 미확인이다. 기존의 전체화면 앱 예외를 유지한다. | 설정 ON/OFF, 숨김·표시, 일반 창 전환 및 전체화면 앱 종료 후 복원을 확인한다. 네이티브 스타일 복원 자체 테스트 통과. |
| ISSUE-003 이동 중 정지 프레임 | 몰티즈 run2는 13프레임 × 80ms × 4회 이후 마지막 프레임을 유지했다. PetInstance.cs와 SpriteLibrary.cs에서 이동 상태가 지속되는 동안 클립의 시간축을 순환시킨다. | 두 패키지의 모든 이동 클립을 12주기 뒤까지 검사했다. 실제 화면에서는 긴 달리기 중 발이 멈추는지 확인한다. |
| ISSUE-004 행동 다양성 | 기본 두 캐릭터는 휴식에서 감정 25%, 이동 30%, 휴식 45%를 선택한다. 이동 시 run과 walk_heart가 절반씩이고 run2와 run3가 다시 절반씩이므로 휴식 선택당 run3 기대 비율은 7.5%다. 각 행동 후 휴식을 거치며 재생 시간이 달라 시간 점유율은 이와 다르다. SpriteLibrary.cs에서 같은 액션의 변형을 섞어 한 바퀴씩 선택한다. PetInstance.cs에서 누락된 sorry를 감정·메뉴에 추가했다. 드래그·낙하·인사는 해당 이벤트에서 실행하며 외부 9행 패키지는 기존 상태별 선택을 사용한다. | 두 캐릭터의 run 변형 한 순환과 모든 감정의 메뉴 실행 경로를 자체 테스트한다. |
| ISSUE-005 아이콘 | 기존 Assets/pet.ico를 몰티즈 첫 프레임으로 만든 16~256px 9종 ICO로 교체했다. EXE와 트레이의 기존 리소스 참조를 재사용하고 ManagerWindow.xaml에 창 아이콘을 명시했다. | 새 EXE, 관리 창 제목, 작업 표시줄 및 트레이의 소형 아이콘을 확인한다. 화면별 외관은 미검증이다. |
| ISSUE-006 움직이는 창 | 탑승 중인 창의 상단을 렌더링 프레임마다 확인한다. 올라오는 창은 펫을 위로 밀고, 좌우 이동 시에는 펫의 수평 좌표를 유지한다. 느린 하강은 따라가며 빠른 하강, 가장자리 이탈과 발판 소실은 낙하로 이어진다. 창 위에서는 자율 모니터 이동을 시작하지 않는다. | 창 위에서 걷는 동안 창을 위·옆·아래로 움직이고, 걸어서 가장자리를 벗어날 때 fall 전환을 확인한다. |
| FEATURE-001 모니터 간 이동 | 설정과 관리 화면에 ‘모니터 간 이동’을 추가했다. 기본값은 꺼짐이다. 활성화하면 배회 시작 시 1/3 확률로 이동 가능한 이웃을 찾는다. DesktopWorld.cs는 물리 픽셀 기준으로 펫이 통과할 만큼 맞닿은 변을 구한다. PetInstance.cs는 통로에 정렬한 뒤 이동하고 도착하면 해당 작업 영역의 중력과 발판 처리를 재개한다. 던지기는 물리 계산 단계마다 통과 가능한 공통 경계와 현재 바닥을 확인하며, 설정을 끄면 화면 끝에서 튕긴다. DPI 변경 시 현재 펫 크기로 통로를 재검사하고 디스플레이 변경 시 경로를 취소한다. | 설정 적용·재시작 후 좌우/상하 배치, 다른 배율, 음수 좌표, 이동 중 모니터 분리, 보조 화면의 창 탑승을 확인한다. 통로의 기하 조건은 자체 테스트했고 실물 혼합 DPI·핫플러그는 미검증이다. |

Release 빌드 오류 0개. WPF 앱 매니페스트의 기존 DPI 선언에 대한 Windows Forms 분석기 경고 WFAC010 1개. Windows에서 Release EXE의 내장 자체 테스트 70개 통과. 반복 실행 방법은 위 SmokeTest.ps1 참고. 사용자 관측 메모리 78~87MB는 기존 버전 측정치다. 이번 변경 후 CPU와 장시간 메모리 추이는 미측정이다.

Windows 경고의 정확한 종류는 원본 메시지가 필요하다. 다운로드한 새 파일은 서명 후에도 파일 평판에 따라 경고가 표시될 수 있다. [Microsoft SmartScreen 설명](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)
