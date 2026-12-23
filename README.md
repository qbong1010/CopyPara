# CopyPara

> **English summary** — CopyPara is a project-oriented file explorer for Windows 10/11. It hosts the native Windows Shell view (`IExplorerBrowser`) inside a WinForms window and adds per-project workspaces: 1–4 split panes, tabs, saved/restored layouts, a Quick Drop popover for Desktop/Documents/Downloads, a project drawer, dark/light themes, and Fluent icons driven by a single design-token file. Single EXE, no installer, .NET Framework 4.8.1. The UI is in Korean. MIT licensed.

**프로젝트마다 탐색기 창 배치를 저장해 두고, 바로 그 상태로 다시 여는 Windows 파일 탐색기입니다.**

![CopyPara 다크 테마 4분할 작업 공간](docs/images/workspace-dark.png)

## 왜 만들었나

한 프로젝트를 할 때 보통 폴더 서너 개를 동시에 엽니다. 기획 자료, 작업 폴더, 검토본, 산출물. Windows 탐색기로는 창을 매번 다시 열고 배치해야 하고, 프로젝트를 바꾸면 그 배치가 사라집니다.

CopyPara는 **프로젝트 = 작업 공간**으로 봅니다. 프로젝트마다 분할 수, 패널별 폴더와 탭, 테마를 저장하고, 프로젝트 탭을 누르면 그 상태로 돌아갑니다. 파일 목록 자체는 Windows Shell이 그리므로 우클릭 메뉴, 드래그, F2 이름 변경, 미리보기, 네트워크 경로 같은 탐색기 동작은 그대로입니다.

## 주요 기능

| 기능 | 설명 |
|---|---|
| **1~4분할 패널** | 한 창에 패널 최대 4개. 분할 비율은 끌어서 조절하고 저장됩니다. 활성 패널은 번호 칩과 강조 테두리로 구분합니다. |
| **파일 검색** | 도구 모음의 `파일 검색…`(`Ctrl+F`)은 활성 패널의 현재 폴더를 이름으로 거릅니다. 하위 폴더는 찾지 않으며 `Esc`나 `F5`로 해제합니다. 파일은 건드리지 않습니다. |
| **탭** | 패널마다 여러 폴더 탭. `Ctrl+T` 새 탭, `Ctrl+F4`·가운데 클릭으로 닫기. |
| **프로젝트 저장·복원** | 프로젝트별 분할·폴더·탭·테마를 저장하고 다음 실행 때 복원합니다. 프로젝트마다 강조 색을 따로 둘 수 있습니다. 복원할 때 보이는 로컬 패널은 배경에서 자동으로 열립니다. |
| **프로젝트 복제·순서 변경** | 프로젝트 줄 오른쪽의 `프로젝트 ▾` 메뉴에서 `이 프로젝트 복제…`를 고르면 그 배치·패널·탭을 틀 삼아 새 프로젝트를 만듭니다. 프로젝트 탭은 끌어 놓거나 탭 우클릭 메뉴(`왼쪽으로 옮기기`·`오른쪽으로 옮기기`)로 순서를 바꿉니다. |
| **주소 줄** | `Ctrl+L`·`Alt+D`로 경로를 직접 입력합니다. 따옴표·공백·`%변수%`·`/`가 섞인 경로나 파일 경로를 붙여 넣어도 열리고, 파일 경로면 그 파일을 선택해 보여 줍니다(실행하지 않습니다). |
| **사라진 폴더 처리** | 열어 둔 폴더가 앱 밖에서 지워지거나 이름이 바뀌면 가장 가까운 상위 폴더로 옮기고 패널을 계속 쓸 수 있게 합니다. 끊긴 네트워크 경로는 옮기지 않고 연결 오류로 표시하며, `F5`로 다시 시도합니다. |
| **Quick Drop** | 사이드바의 바탕 화면·문서·다운로드·카카오톡 받은 파일을 누르면 작은 팝오버로 열립니다. 메신저나 브라우저로 바로 끌어다 놓을 때 씁니다(복사 전용). |
| **프로젝트 관리 드로어** | 프로젝트 기간, 마일스톤, 자료 폴더, 연락처 메모를 프로젝트 옆에 둡니다. |
| **이름이 겹치는 붙여넣기** | 같은 폴더에 복사해 붙여넣으면 탐색기처럼 `이름 - 복사본`을 만듭니다. 다른 폴더에서 이름이 겹치면 덮어쓰기·건너뛰기·둘 다 보관 중에서 고릅니다(겹치지 않는 항목은 그대로 진행, 취소하면 아무것도 바꾸지 않음). 폴더끼리 겹치면 합치지 않습니다. 같은 폴더에 잘라내기 후 붙여넣기는 아무것도 바꾸지 않습니다. |
| **이동 되돌리기** | 이 앱에서 한 같은 볼륨 내 이동을 `Ctrl+Z`로 원래 위치로 되돌립니다. 파일 식별자를 확인해 안전할 때만 되돌립니다. |
| **다크 / 라이트** | 도구 모음의 `…` 메뉴에서 앱 안에서 즉시 전환합니다. Windows 전역 테마는 건드리지 않습니다. 고대비 모드에서는 시스템 색을 따릅니다. |
| **Fluent 아이콘** | Windows 11은 Segoe Fluent Icons, Windows 10은 Segoe MDL2 Assets를 씁니다. 둥근 모서리는 DWM으로 처리합니다. |
| **디자인 토큰** | 색·간격·반경·글자 크기를 `design/tokens.json` 한 파일에서 바꿉니다. |
| **사이드바 개인화** | 섹션 접기, 바로가기 추가·이름 변경·순서 변경, 아이콘 레일로 접기. 파일 목록·주소 줄·Windows 탐색기의 폴더를 `바로가기`·`작업 위치`로 끌어 놓으면 고정됩니다(파일은 옮기지 않습니다). |

### 단축키

| 키 | 동작 |
|---|---|
| `Ctrl+T` / `Ctrl+F4` | 새 탭 / 현재 탭 닫기 |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | 다음 / 이전 탭 |
| `Ctrl+Alt+→` / `Ctrl+Alt+←` | 다음 / 이전 프로젝트 |
| `F6` | 다음 패널로 활성 패널 이동 |
| `Ctrl+L` / `Alt+D` | 경로 직접 입력 |
| `Ctrl+F` | 파일 검색 (`Esc`로 해제) |
| `Alt+←` / `Alt+→` / `Alt+↑` | 뒤로 / 앞으로 / 상위 폴더 |
| `F5` | 새로 고침 |
| `Ctrl+Z` | 이 앱에서 한 이동 되돌리기 |
| `Ctrl+N` / `Ctrl+W` | 새 창 / 창 닫기 |
| `Alt+I` | 프로젝트 관리 드로어 |
| `Ctrl+K` | AI 도우미 |

<table>
<tr>
<td width="50%"><img src="docs/images/workspace-light.png" alt="라이트 테마"><br><sub>라이트 테마</sub></td>
<td width="50%"><img src="docs/images/tabs-dark.png" alt="패널 탭"><br><sub>2분할과 패널 탭</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/images/quick-drop.png" alt="Quick Drop"><br><sub>Quick Drop 팝오버</sub></td>
<td width="50%"><img src="docs/images/project-drawer.png" alt="프로젝트 관리 드로어"><br><sub>프로젝트 관리 드로어</sub></td>
</tr>
</table>

### 선택 기능: AI 도우미

프로젝트 관리 드로어에서 선택한 파일 범위를 요약·비교하는 도우미를 쓸 수 있습니다. 기본값은 꺼져 있고, 다음 중 하나를 사용자가 직접 고릅니다.

- **Ollama** — 내 PC의 loopback 주소(`127.0.0.1`)만 허용합니다. 외부 전송 없음.
- **Codex CLI / Claude Code CLI** — 이미 설치·로그인한 CLI를 호출합니다. 앱은 API 키를 받거나 저장하지 않습니다.

실행할 때마다 보낼 파일·본문 미리보기를 보여 주고, 사용자가 동의 체크를 해야 보냅니다. 결과는 "검토가 필요한 초안"으로 표시됩니다.

## 설치·실행

- **요구 사항**: Windows 10 또는 11 (x64), .NET Framework 4.8.1 (Windows 11에는 기본 포함)
- **설치 없음**: EXE 하나를 아무 폴더에 두고 실행합니다. 관리자 권한이나 폰트 설치가 필요 없습니다.

### 다운로드

1. [Releases](https://github.com/qbong1010/CopyPara/releases)에서 `CopyPara-v0.2.0-win-x64.zip`을 받습니다.
2. (권장) 함께 올린 `CopyPara-v0.2.0-win-x64.zip.sha256`의 값과 비교합니다.
   ```powershell
   Get-FileHash .\CopyPara-v0.2.0-win-x64.zip -Algorithm SHA256
   ```
3. 새 폴더에 압축을 풀고 `CopyPara.exe`를 실행합니다.

> 코드 서명이 없는 실행 파일이라 처음 실행할 때 Windows SmartScreen이 "Windows의 PC 보호" 경고를 띄울 수 있습니다. 해시를 확인했다면 **추가 정보 → 실행**을 누르세요. 불안하면 아래처럼 소스에서 직접 빌드할 수 있습니다.

- 처음 실행하면 사이드바의 **임시 데모 열기**로 합성 폴더를 열어 기능을 둘러볼 수 있습니다.
- 설정은 `%LOCALAPPDATA%\ProjectExplorer\`에 저장됩니다(`workspaces.json`, `actions.json`, `sidebar.json`, `file-moves-v1.json`). 이전 이름(프로젝트 탐색기) 시절의 설정도 그대로 이어서 씁니다. 지우면 초기 상태로 돌아갑니다.

## 소스에서 빌드

Windows PowerShell 5.1에서:

```powershell
git clone https://github.com/qbong1010/CopyPara.git
cd CopyPara
.\build.ps1                # bin\CopyPara.exe 생성
.\bin\CopyPara.exe
```

- Visual Studio나 NuGet이 필요 없습니다. Windows에 들어 있는 .NET Framework C# 컴파일러(`csc.exe`)로 `src\*.cs`를 한 번에 빌드합니다.
- 다른 이름으로 만들려면 `.\build.ps1 -OutputName MyExplorer.exe`.
- `build.ps1`은 먼저 `design/gen-tokens.ps1`을 실행해 `design/tokens.json`에서 `src/Tokens.g.cs`를 다시 만듭니다.

## 디자인 토큰 바꾸기

색·간격·반경·글자 크기는 [`design/tokens.json`](design/tokens.json)이 단일 원천입니다.

```powershell
# 1. design/tokens.json 수정 (예: colors.dark.Accent)
# 2. 다시 빌드 — src/Tokens.g.cs가 갱신됩니다
.\build.ps1
# 3. (선택) 디자인 시스템 시트 미리보기 — Python 3 + Playwright 필요
.\design\build-sheet.ps1
# 4. tokens.json과 Tokens.g.cs를 함께 커밋
```

자세한 구조는 [design/README.md](design/README.md)를 보세요.

![디자인 시스템 시트](docs/images/design-system.png)

## 테스트

```powershell
.\test.ps1                 # 빌드 + 전체 자동 점검
.\test.ps1 -Mode Tokens    # 토큰 원천과 생성 코드가 같은지만 확인
.\test.ps1 -Mode Theme -SkipBuild
```

- 점검은 앱 EXE를 `--isolated --probe`로 실행해 **별도의 private Windows desktop**에서 돌립니다. 사용 중인 화면·마우스·키보드·클립보드를 건드리지 않고, 임시 폴더의 합성 파일만 씁니다.
- 결과는 `artifacts\<시각>_<모드>\*_probe.json`·`.md`에 남습니다. 실패 항목이 하나라도 있으면 스크립트가 실패합니다.
- 모드: `All`(기본), `Full`, `Memory`, `Demo`, `Design`, `Panels`, `Polish`, `Theme`, `Tabs`, `Address`, `Vanish`, `Borderless`, `Workspaces`, `Actions`, `Management`, `Subscriptions`, `Feedback`, `Tokens`. (`Feedback`은 `All`에 들어 있지 않아 따로 돌립니다.)
- 실제 메뉴 클릭·창 배치 재현: `.\tests\verify-card-flows.ps1` (빌드 후).
- 이름이 겹치는 붙여넣기 재현(다크·라이트): `.\tests\verify-paste-conflict.ps1` (빌드 후). 시스템 클립보드는 쓰지 않습니다.
- 메모리·핸들 측정: `.\measure-resources.ps1`.

## 구조

| 경로 | 내용 |
|---|---|
| `src/Program.cs` | 진입점, 명령줄 옵션(`--isolated`, `--probe`, `--drop-target` 등) |
| `src/ExplorerForm.cs` | 메인 창: 사이드바, 프로젝트 탭줄, 도구줄, 상태줄 |
| `src/PaneWorkspace.cs` | 1~4분할 패널과 분할 비율 |
| `src/Toolbar.cs`, `src/StatusLine.cs`, `src/ListFilter.cs` | 도구 모음, 상태 줄, 파일 검색(이름 거르기) |
| `src/AddressInput.cs`, `src/FolderVanish.cs` | 주소 줄 입력 정리, 사라진 폴더 처리 |
| `src/PasteConflict.cs` | 이름이 겹치는 붙여넣기 |
| `src/ExplorerHost.cs`, `src/ShellInterop.cs` | `IExplorerBrowser` 호스팅과 Shell COM 상호 운용 |
| `src/ShellDarkView.cs`, `src/ShellRowDrawing.cs` | 다크 테마 파일 목록 그리기 |
| `src/Projects.cs`, `src/ProjectIndex.cs` | 프로젝트 저장·복원 |
| `src/ProjectManagement.cs` | 프로젝트 관리 드로어 |
| `src/QuickDrop.cs` | Quick Drop 팝오버 |
| `src/FileMoveHistory.cs` | 이동 기록과 `Ctrl+Z` 되돌리기 |
| `src/SidebarCustomization.cs`, `src/SidebarPinDrop.cs` | 사이드바 개인화, 끌어서 고정 |
| `src/AppTheme.cs`, `src/Tokens.g.cs` | 팔레트와 생성된 디자인 토큰 |
| `src/DarkMenus.cs`, `src/Win11Effects.cs`, `src/UiIcons.cs` | 메뉴·DWM 효과·아이콘 글꼴 |
| `src/AssistantOverlay.cs`, `src/LocalModel.cs`, `src/SubscriptionCli.cs` | 선택 기능 AI 도우미 |
| `src/*Probe.cs`, `src/IsolatedRunner.cs` | 격리 데스크톱 자동 점검 |
| `design/` | 토큰 원천, 생성기, 디자인 시스템 시트 |
| `tests/` | 토큰 검사, GUI 재현 도구 |

## 알려진 한계

- **Windows 전용**입니다. .NET Framework 4.8.1 WinForms라 다른 OS에서는 동작하지 않습니다.
- UI 문구는 **한국어만** 있습니다. 다국어화는 아직 없습니다.
- 파일 목록은 Windows Shell이 그리므로, 일부 Shell 확장·특수 폴더(제어판, 휴지통 등)는 다크 테마 색이 완전히 적용되지 않을 수 있습니다.
- `Ctrl+Z` 이동 되돌리기는 **같은 로컬 볼륨 안의 이동**만 지원합니다. 복사·삭제·이름 변경·네트워크·클라우드 경로, 그리고 파일을 덮어쓴 붙여넣기는 되돌리지 않습니다.
- 여러 창을 열 수 있지만, 다음 실행 때 자동으로 다시 열리는 것은 기본 창뿐입니다.
- 코드 서명된 릴리스가 없어 SmartScreen 경고가 뜰 수 있습니다.
- 실제 모니터 DPI 변경, 물리 마우스로 두 앱 사이 드래그 같은 일부 동작은 자동 점검 범위 밖입니다.

## 기여하기

버그 신고, 기능 제안, PR 모두 환영합니다. [CONTRIBUTING.md](CONTRIBUTING.md)에 빌드·테스트 방법과 코드 규칙을 정리해 두었습니다. 이슈를 올릴 때 스크린샷에 개인 파일명·경로가 보이지 않게 해 주세요.

## 라이선스

[MIT](LICENSE).

제3자 구성 요소([THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)):

- **Google Material Icons** (`assets/MaterialIcons-Regular.ttf`) — Apache License 2.0. [assets/MaterialIcons-LICENSE.txt](assets/MaterialIcons-LICENSE.txt), [assets/NOTICE.txt](assets/NOTICE.txt). 아이콘 글꼴의 마지막 대체용으로만 EXE에 포함됩니다.
- Segoe Fluent Icons / Segoe MDL2 Assets / Segoe UI Variable은 Windows에 들어 있는 시스템 글꼴을 사용하며 재배포하지 않습니다.
