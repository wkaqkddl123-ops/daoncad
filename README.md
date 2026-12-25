# 다온CAD 0.1.0

AutoCAD 2022~2027용 업무 자동화 플러그인입니다. 지형·측량, 토목·인프라, 수량산출·엑셀, 치수·주석, 심볼·블록, 텍스트, 도면 정리, 기하 가공 등 784개 명령이 리본과 명령 팔레트로 들어 있습니다.

소스를 받아 **누구나 고치고 다시 빌드할 수 있습니다.** 단, **상업적 이용은 안 됩니다** (아래 라이선스).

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
