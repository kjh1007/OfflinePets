# OfflinePets

[![Windows build](https://github.com/kjh1007/OfflinePets/actions/workflows/windows.yml/badge.svg)](https://github.com/kjh1007/OfflinePets/actions/workflows/windows.yml) [![Release](https://img.shields.io/github/v/release/kjh1007/OfflinePets)](https://github.com/kjh1007/OfflinePets/releases/latest)

바탕화면에서 돌아다니고, 창 위에 올라가고, 서로 인사하는 작은 데스크톱 펫입니다.

Windows용 WPF 앱으로, 설치 프로그램이나 별도의 .NET 런타임 없이 EXE 하나로 실행할 수 있습니다. 기본 캐릭터는 몰티즈와 리트리버이며, OpenPets 규격의 캐릭터도 가져올 수 있습니다.

## 다운로드

[![Windows x64 다운로드](https://img.shields.io/badge/Windows-x64%20%EB%8B%A4%EC%9A%B4%EB%A1%9C%EB%93%9C-0078D4?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/kjh1007/OfflinePets/releases/latest/download/OfflinePets-win-x64.exe) [![Windows ARM64 다운로드](https://img.shields.io/badge/Windows-ARM64%20%EB%8B%A4%EC%9A%B4%EB%A1%9C%EB%93%9C-555555?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/kjh1007/OfflinePets/releases/latest/download/OfflinePets-win-arm64.exe)

일반적인 Intel·AMD PC는 **x64**, ARM 기반 Windows PC는 **ARM64**를 선택하세요. Windows 10/11을 지원합니다.

[릴리스 및 이전 버전 보기](https://github.com/kjh1007/OfflinePets/releases)

받은 EXE를 원하는 폴더에 두고 실행하면 됩니다. 관리자 권한은 필요하지 않습니다.

새 버전이 나오면 관리 창의 **업데이트 확인** 버튼으로 변경사항을 보고 설치할 수 있습니다. **업데이트 내역** 버튼에서 설치 버전까지의 변경사항을 오프라인으로 확인할 수 있습니다. 업데이트에 동의하면 현재 실행 환경에 맞는 EXE를 다운로드하고, 파일 크기와 SHA-256을 확인한 뒤 교체·재시작합니다. 자동 업데이트를 사용하려면 EXE를 쓰기 가능한 폴더에 보관하세요.

> 코드 서명이 없는 배포본은 Windows SmartScreen 경고가 표시될 수 있습니다. 파일은 이 저장소의 Releases에서 받으세요.

## 사용법

| 조작 | 동작 |
| --- | --- |
| 펫 좌클릭 | 인사 |
| 펫 드래그 | 위치 이동, 놓으면 낙하 |
| 펫을 빠르게 끌었다 놓기 | 던지기, 바닥이나 화면 가장자리에서 반동 |
| 펫 우클릭 | 행동 선택, 복제, 정지, 제거 |
| 트레이 아이콘 더블클릭 | 펫 관리 창 열기 |
| 트레이 아이콘 우클릭 | 전체 정지·재개, 숨김·표시, 종료 |

### 주요 기능

- **스케줄 관리** — 트레이 또는 펫 관리에서 별도 스케줄 창을 열어 요일별 시점/구간 일정, 노동 등 지정 행동, 사전·정시·종료 알림을 설정합니다. 알림 강도별 말풍선을 지원하며 설정은 로컬 schedules.json에 저장됩니다. 신규 점프 클립이 준비되기 전에는 강조/집중도 기존 펫 위치에 표시합니다.

- **여러 마리 관리** — 최대 12마리까지 추가하고 이름, 크기, 정지 상태를 개별 설정할 수 있습니다.
- **자율 행동** — 걷기, 달리기, 휴식, 다양한 감정 표현과 펫끼리 인사하기. 같은 행동의 여러 애니메이션은 순서를 섞어 재생합니다.
- **창 위에서 놀기** — 열린 창의 상단에 착지합니다. 창이 위로 움직이면 함께 올라가고, 발판이 사라지거나 가장자리를 벗어나면 떨어집니다.
- **모니터 간 이동** — 옵션을 켜면 서로 맞닿은 화면 사이를 이동합니다. 기본값은 꺼짐입니다.
- **항상 위에 표시** — 다른 창 위에 펫을 표시합니다. 전체화면 앱 사용 시에는 해당 화면의 펫을 뒤로 보냅니다.
- **자동 시작 및 설정 저장** — Windows 로그인 시 실행하도록 설정할 수 있으며, 펫의 위치와 설정을 로컬에 저장합니다.

## 나만의 펫 추가하기

관리 창에서 외부 펫의 `pet.json`을 선택하면 됩니다. JSON과 스프라이트 이미지는 같은 폴더에 둡니다.

```json
{
  "id": "my-pet",
  "displayName": "My Pet",
  "description": "My desktop pet.",
  "spritesheetPath": "spritesheet.webp"
}
```

| 규격 | 이미지 크기 | 배열 |
| --- | --- | --- |
| OpenPets V1 | 1536 × 1872 | 8열 × 9행 |
| OpenPets V2 | 1536 × 2288 | 8열 × 11행 |

한 프레임의 크기는 192 × 208px입니다. V2는 `pet.json`에 `"spriteVersionNumber": 2`를 지정하며, 현재 공통 9개 행동 행만 지원합니다.

행 순서는 `idle`, `running-right`, `running-left`, `waving`, `jumping`, `failed`, `waiting`, `running`, `review`입니다.

WebP를 읽을 수 없는 Windows 환경에서는 [Convert-WebP.html](tools/Convert-WebP.html)을 로컬 브라우저에서 열어 PNG로 변환한 다음, `spritesheet.png`를 원본과 같은 폴더에 저장하면 됩니다.

가져온 펫은 `%LOCALAPPDATA%\OfflinePets\Pets\<id>`에 보관됩니다. 화면에서 펫을 제거해도 패키지는 남아 있으므로 다시 추가할 수 있습니다. 같은 ID의 패키지는 덮어쓰지 않습니다.

ID는 안전한 ASCII 소문자 형식(최대 64자)을 사용하며 `retriever`, `builtin`은 예약되어 있습니다. 이미지와 JSON의 크기 제한은 각각 24 MiB, 128 KiB입니다. SVG, ZIP, 외부 URL, OpenPets 플러그인, V2의 추가 행동은 지원하지 않습니다.

## 개발 및 빌드

Windows, .NET 8 SDK, Visual Studio 2022 17.8 이상(.NET 데스크톱 개발 워크로드)을 기준으로 개발합니다. `OfflinePets.sln`을 열어 F5로 실행하거나 PowerShell에서 빌드할 수 있습니다.

```powershell
dotnet build .\OfflinePets.sln -c Release
.\SmokeTest.ps1
.\Publish.ps1 -Runtime win-x64
```

ARM64 배포본은 `-Runtime win-arm64`로 빌드합니다. 결과는 `publish\<runtime>\OfflinePets.exe`에 생성됩니다. 캐릭터 리소스와 .NET 런타임이 포함된 압축 단일 EXE입니다.

코드 서명이 필요한 경우 Windows SDK의 SignTool과 인증서를 준비한 뒤 `Publish.ps1`에 `-CertificateThumbprint`, `-TimestampServer`를 지정할 수 있습니다.

### 배포

GitHub Actions에서 Windows x64·ARM64 빌드와 EXE 자체 테스트를 수행합니다. `main`의 [`OfflinePets.csproj`](OfflinePets/OfflinePets.csproj)에서 버전을 올리면 두 빌드가 통과한 뒤 해당 버전의 GitHub Release가 자동으로 생성됩니다. 이미 배포된 버전은 다시 게시하지 않습니다.

### 신규 애니메이션 원본 추가 (Codex 불필요)

GitHub 저장소의 `AnimationSources/<pet>/<action>/<clip>.webp`에 360×360 애니메이션 WebP를 업로드합니다. `pet`은 `maltese` 또는 `retriever`입니다. 예를 들어 `AnimationSources/maltese/eat/eat2.webp`는 기존 간식 먹기 동작의 새 변형입니다. `AnimationSources/maltese/eat.webp`처럼 짧은 경로도 지원합니다(기존 ID라면 기존 액션을 유지하며 교체하고, 신규 ID라면 파일명을 액션명으로 사용).

- 기존 액션의 새 변형은 C# 변경이 필요 없습니다. 완전히 새로운 액션은 `PetInstance.IdleEmotions` 및 `PetManager`의 메뉴 이름에 등록하고 양쪽 펫에 해당 액션을 준비합니다.
- CI는 원본 프레임별 시간과 반복 횟수를 읽고 4열 PNG 시트 및 JSON을 생성합니다. PNG를 다시 읽어 프레임 픽셀을 검증합니다. 기존 클립은 원본이 따로 올라오지 않으면 그대로 유지됩니다.
- 생성물은 빌드 아티팩트로만 전달되며 저장소에 자동 커밋하지 않습니다. 로컬 빌드가 필요하면 Python 3.12와 Pillow 12.3.0을 설치하고 `python tools/convert_animations.py --output OfflinePets/Assets/Clips`를 먼저 실행합니다.
- 새 실행파일 배포가 필요하면 원본 및 코드 등록을 완료한 뒤 프로젝트 버전을 올립니다. 기존 배포 버전은 덮어쓰지 않습니다.
- 원본은 재배포 권한을 확인한 이미지에 한해 업로드하세요.

## 오프라인 동작

일반적인 펫 동작에는 인터넷 연결이 필요하지 않습니다. 네트워크는 사용자가 업데이트 확인 및 다운로드를 요청할 때 사용합니다.

모든 펫은 하나의 WPF 프로세스에서 실행되며, 설정은 `%LOCALAPPDATA%\OfflinePets\settings.json`에 저장됩니다. 창 위 착지에는 Windows의 창 위치와 가시 여부를 사용하지만 창 제목, 내용, 화면 캡처, 키 입력은 수집하지 않습니다.

## 변경 이력

### v0.2.1 · 2026-11-30

- 일반 이동 중 펫이 화면 하단을 벗어나지 않도록 작업 영역 경계를 보정했습니다.
- 내부 좌표와 실제 Windows 창 위치가 달라졌을 때 위치를 복원하도록 수정했습니다.
- 위 두 문제에 대한 회귀 테스트를 추가했습니다.
- 프로젝트 버전 변경에 따른 GitHub Release 자동 배포를 구성했습니다.

### v0.2.0 · 2026-11-30

- 관리 창에 업데이트 확인 기능을 추가했습니다. 다운로드한 EXE의 크기와 SHA-256을 검증한 뒤 교체합니다.
- Windows x64·ARM64 단일 EXE 배포와 GitHub Actions 자동 빌드를 구성했습니다.
- 로그인 시 자동 시작 바로가기에서 실제 실행 파일 경로를 사용하도록 수정했습니다.

### 이전 변경

- 긴 이동 중 애니메이션이 멈추는 문제 수정 및 행동 다양화.
- 움직이는 창과의 접촉, 낙하·던지기 물리 및 다중 모니터 이동 개선.
- 항상 위에 표시 상태 복원, 몰티즈 아이콘 적용.
- 선택적 Authenticode SHA-256 코드 서명 및 검증 지원.

전체 변경 내역은 [Releases](https://github.com/kjh1007/OfflinePets/releases)와 [커밋 기록](https://github.com/kjh1007/OfflinePets/commits/main/)에서 확인할 수 있습니다.

## 알려진 제한

- v0.2.1의 x64·ARM64 빌드 및 자동 테스트는 통과했습니다. 실제 PC에서의 자체 업데이트와 화면 하단 이탈 재현 여부는 별도 확인이 필요합니다.
- 서로 다른 DPI의 모니터 연결·해제, 장시간 CPU·메모리 사용량, 실제 인증서를 사용한 코드 서명은 아직 검증하지 않았습니다.
- 펫끼리 물리적으로 충돌하지는 않습니다. 창의 둥근 모서리나 복잡한 가려짐도 완벽하게 반영하지 않습니다.

## Credits

- [OpenPets](https://docs.openpets.dev/desktop/) — 스프라이트 규격 및 애니메이션 구성 참고. [원본 라이선스](OfflinePets/OpenPets-LICENSE.txt)
- OfflinePets의 WPF 엔진은 별도로 구현했습니다. eSheep 및 OpenPets의 실행 코드를 사용하지 않습니다.

캐릭터 이미지의 재배포 권리는 별도로 확인해야 합니다. OpenPets의 소프트웨어 라이선스가 모든 캐릭터 이미지의 사용 권한을 보장하는 것은 아닙니다.
