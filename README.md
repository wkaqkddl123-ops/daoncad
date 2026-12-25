# 다온CAD 0.1.0

AutoCAD에서 반복하던 도면 작업을 명령 하나로 끝내기 위해 만든 업무 자동화 플러그인입니다. 토목·측량·설계 실무에서 매일 쓰던 기능을 모아 지형·측량, 토목·인프라, 수량산출·엑셀, 치수·주석, 심볼·블록, 텍스트, 도면 정리, 기하 가공 등 784개 명령으로 정리했습니다. 모든 명령은 리본과 명령 팔레트(한글 이름 검색)로 실행하고, 대부분 설정 창에서 고른 값을 다음 실행 때 기억합니다.

소스를 받아 **누구나 고치고 다시 빌드할 수 있습니다** — 직접 개발해도 되고, 여러 AI 모델로 자기 업무 컨셉에 맞게 바꿔 써도 됩니다. 단, **상업적 이용은 안 됩니다** (아래 라이선스).

## 라이선스

[PolyForm Noncommercial 1.0.0](LICENSE.md)

- 개인 학습·연구·취미·비영리 단체·공공기관 업무 등 비상업 목적이면 사용·수정·재배포할 수 있습니다.
- 판매, 유료 서비스, 영리 회사의 업무용 사용 등 상업적 이용은 허용되지 않습니다.
- 재배포할 때는 `LICENSE.md`와 첫 줄의 `Required Notice:` 문구를 함께 넣어야 합니다.

## 지원 AutoCAD

| 빌드 대상 | AutoCAD | 번들 폴더 |
|---|---|---|
| net48 | 2022~2024 (R24.x) | Contents/R24 |
| net8.0-windows | 2025~2026 (R25.x) | Contents/R25 |
| net10.0-windows | 2027 (R26.0) | Contents/R26 |

## 빌드

필요한 것 (Windows):
- .NET SDK 10 (net8·net10 대상과 net48 빌드 모두 이 SDK로 됩니다)
- .NET Framework 4.8 Developer Pack
- AutoCAD API는 NuGet `AutoCAD.NET` 참조 패키지로 받습니다. Autodesk DLL은 저장소·번들에 넣지 않으며, 실행 시 설치된 AutoCAD의 것을 씁니다.

```powershell
dotnet restore DaonCad.sln
dotnet build DaonCad.sln -c Release
```

번들(설치 폴더) 만들기:

```powershell
powershell -File tools\make_bundle.ps1 -SkipBuild
```

`dist\DaonCAD.bundle` 이 만들어집니다. `-Install` 을 붙이면 `%APPDATA%\Autodesk\ApplicationPlugins` 에 바로 설치합니다.

## 설치 (미리 빌드한 파일)

1. `DaonCAD.bundle` 폴더를 `%APPDATA%\Autodesk\ApplicationPlugins` 에 복사합니다.
2. AutoCAD를 다시 켜면 '다온CAD' 리본이 생깁니다.
3. 명령 팔레트에서 한글 이름으로 검색해 실행할 수 있습니다.

## 지도 API 키

배경지도(브이월드 등) 기능은 각자 발급받은 API 키가 필요합니다. 소스와 배포 파일에는 키가 들어 있지 않습니다.
발급·등록 방법: [docs/API키_등록_안내.pdf](docs/API키_등록_안내.pdf)

**발급받은 키를 소스에 적어 올리지 마세요.**

## 내 방식대로 고쳐 쓰기 — 직접 개발하거나 AI와 함께

다온CAD는 **받아서 그대로 쓰는 프로그램이 아니라, 각자 자기 업무에 맞게 고쳐 쓰라고 공개한 소스**입니다.
설치한 사람이 직접 소스를 고치거나, Claude·ChatGPT·Gemini·Codex 같은 여러 AI 모델에게 맡겨 **자기 회사 표준·도면 스타일·작업 순서(컨셉)에 맞게 바꿔 써도 됩니다.**

- 레이어 이름, 문자 높이, 표 양식, 치수 스타일을 우리 회사 표준으로 바꾸기
- 자주 쓰는 명령 몇 개만 남기고 나만의 리본 만들기
- 없는 기능을 새로 만들어 넣기 (예: 우리 발주처 수량표 양식으로 바로 출력)
- 명령 이름·메뉴 구성을 내 손에 맞게 다시 짜기

### AI에게 맡길 때 이렇게 시작해 보세요

1. 이 저장소를 내려받아 AI 코딩 도구(예: Claude Code, Codex, Cursor 등)에서 폴더를 엽니다.
2. 먼저 구조를 읽히세요: *"README와 src 폴더 구조를 읽고, 수량산출 명령이 어디 있는지 알려줘"*
3. 바꾸고 싶은 것을 구체적으로 말하세요: *"길이 집계표에 '비고' 열을 추가하고, 표 문자 높이 기본값을 3으로 바꿔줘"*
4. 고친 뒤 빌드해서 AutoCAD에서 직접 확인하세요 (`dotnet build` → `tools\make_bundle.ps1 -Install`).

길잡이:
- 명령 목록: `src/DaonCad.Core/Resources/commands.tsv` (명령 이름·한글 이름·탭·패널)
- 기능 코드: `src/DaonCad.Civil`(지형·토목), `src/DaonCad.General`(도면·문자·치수·수량 등)
- 설정 창은 각 명령의 `...Settings` 클래스 속성에 `[Setting(...)]` 을 붙이면 자동으로 만들어집니다.

### 지켜 주실 것
- 고친 판도 **비상업 목적**으로만 쓰고 나눌 수 있습니다 (PolyForm Noncommercial).
- 다시 배포할 때는 LICENSE.md와 `Required Notice` 문구를 함께 넣어 주세요.
- AI에게 코드를 보여 줄 때 **API 키나 회사 기밀 도면을 붙여 넣지 마세요.**
- 고친 결과(버그 수정·좋은 기능)는 Issues나 Pull Request로 나눠 주시면 다음 판에 반영하겠습니다.

## 폴더 구성

```
src/DaonCad.Core     공통 기반 (설정, 명령 목록, 잠금·실행기, UI 공용)
src/DaonCad          리본·팔레트·앱 진입점
src/DaonCad.Civil    지형·측량, 토목·인프라
src/DaonCad.General  도면·문자·치수·블록·편집·수량·유틸리티
bundle/              AutoCAD 자동 로드 매니페스트 (PackageContents.xml, BOM 없이 유지)
tools/make_bundle.ps1  번들 만들기
```

명령 목록은 `src/DaonCad.Core/Resources/commands.tsv` (열: ID, 명령, 이름, 탭, 패널) 입니다. 새 명령을 넣으면 여기에도 한 줄 추가하세요.

## 상표

AutoCAD는 Autodesk, Inc.의 상표입니다. 이 프로젝트는 Autodesk와 관련이 없습니다.
