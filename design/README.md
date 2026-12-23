# 디자인 토큰

`design/tokens.json` 하나가 색·간격·반경·선·글자·크기·여백·알파의 **단일 원천**이다. 앱과 디자인 시스템 시트가 모두 이 파일을 읽는다.

## 흐름

```
design/tokens.json 수정
  → .\build.ps1                 # design/gen-tokens.ps1이 src/Tokens.g.cs를 다시 만들고 EXE를 빌드
  → .\design\build-sheet.ps1    # 같은 tokens.json으로 시트 HTML·PNG를 design/out/에 만듦
  → git add design/tokens.json src/Tokens.g.cs   # 둘을 함께 커밋
```

- `build.ps1`은 PowerShell 생성기만 부른다. 빌드에 Python·NuGet 의존이 없다.
- 앱은 실행 중에 JSON을 읽지 않는다. `Tokens.g.cs`의 `const`/`static readonly` 값으로 컴파일된다.
- `.\test.ps1`(기본 `All`) 또는 `.\test.ps1 -Mode Tokens`가 `tests/verify-tokens.ps1`로 원천과 생성물이 같은지, `AppTheme.cs`에 색 리터럴이 다시 들어오지 않았는지 검사한다. 어긋나면 실패한다.
- 시트 생성에는 Python 3과 Playwright(Chromium)가 필요하다(빌드에는 필요 없음). 출력 `design/out/`은 커밋하지 않는다. 파일명은 `YYMMDD_` 접두.

## tokens.json 구조

| 위치 | 생성되는 코드 | 쓰는 곳 |
|---|---|---|
| `colors.dark.<이름>`, `colors.light.<이름>` (`#RRGGBB`) | `Tokens.Dark.<이름>`, `Tokens.Light.<이름>` (`0xRRGGBB`) | `Palette` 기본 색 |
| `groups.mix` | `Mix<이름>[Dark/Light]` (%) | `Palette` 파생 색 비율 (`Mix(a,b,p)`), 대비 보정 단계 |
| `groups.contrast` | `ContrastTarget`, `PaneStripeContrast` | `ProjectAccent` 대비 목표, 패널 칩 색 띠의 비텍스트 대비 목표 |
| `groups.pane` (`color`) | `ProjectDefault`, `Pane1..4` | 프로젝트·패널 식별 색(패널 칩의 왼쪽 색 띠와 비활성 칩 틴트) |
| `groups.alpha` | `ScrollAlpha*` | 스크롤 thumb |
| `groups.space` / `radius` / `stroke` / `font` / `size` / `icon` / `text` | 같은 이름의 상수 | 레이아웃·그리기 |
| `groups.padding` (`[왼, 위, 오, 아래]`) | `static readonly Padding` | 컨트롤 안쪽 여백·바깥 여백 |

값이 `{ "dark": a, "light": b }`이면 `<이름>Dark`, `<이름>Light` 두 상수가 생긴다. 새 그룹을 추가할 때 `type`은 `int | float | double | color | padding` 중 하나다.

## 코드에 남는 것

- 고대비 모드: 모든 색은 `SystemColors`로 바뀐다(`AppTheme.cs`의 `Pick`).
- 계산 공식: `Mix`, 상대 휘도, `AccentFor`(대비 보정), `PaneChipFill`·`PaneChipInk`·`PaneStripe`(패널 칩 틴트·글자·색 띠 대비 보정), `Tokens.Scale`(= `U()`, `FontBody` 기준 배율이라 본문 글자 크기를 바꿔도 레이아웃 px는 그대로).
- 파일 목록(IExplorerBrowser)은 Shell이 그리며 색 토큰만 받는다.
