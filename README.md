# 연애 생존 시뮬레이터 — Unity / C# 버티컬 슬라이스

[![checks](https://github.com/leejunyoung0610/survival_roguelike/actions/workflows/checks.yml/badge.svg)](https://github.com/leejunyoung0610/survival_roguelike/actions/workflows/checks.yml)

남자 시점 연애 생존 시뮬레이터(모바일·스팀 출시 목표)의 플레이 가능한 첫 슬라이스다. 썸 4주(소개팅 다음 날 → 고백)를 카드 24장으로 끝까지 플레이할 수 있다.
게임 규칙은 Unity에 의존하지 않는 C# 엔진(`Core`)에 있고, Unity 화면·밸런스 시뮬레이터·CI가 **같은 엔진 코드**를 돌린다.

## 숫자로 보는 현재 상태

아래 숫자는 전부 이 저장소에서 다시 돌려서 같은 값을 얻을 수 있다 (시뮬레이션은 시드 고정이라 결정적).
`tools/check_all.sh`가 이 검사들을 한 번에 돌리고, GitHub Actions가 push마다 같은 스크립트를 돌린다 (로컬 약 40초).

| 항목 | 내용 | 확인 명령 |
| --- | --- | --- |
| 엔진 | C# 3,670줄, UnityEngine 참조 없음 — netstandard2.1 + C# 9로 따로 컴파일 | `dotnet build sim/CoreCheck` |
| Unity 연결부 | 에디터 없이 UnityEngine 참조 DLL로 타입 체크, 컴파일 경로 4종(에디터·iOS·Android·2023+) 오류 0 | `dotnet build sim/UnityCheck` |
| 결정성 | 시드 50개 전체 이벤트 로그 동일, 3주차에 저장→불러오기 한 판 = 끊지 않은 판 | `--selftest` |
| 무작위 플레이 | 3,000판 경고 0·진행 멈춤 0, 그녀 조합 1,920가지 전부 등장 | `--selftest` |
| 무대 | 무작위 300판을 매 단계 그려서 7,970회 예외 0, 요청된 스프라이트 104종 누락 0 | `--selftest` |
| 콘텐츠 | 시트(CSV) → 게임 JSON 변환 왕복 일치, RSA-SHA256 서명 팩의 변조·앱 버전·해시·바뀐 파일만 받기 검사 | `sheets.py roundtrip`, `--selftest` |
| 분석 | 가상 유저 300명·21일 이벤트 51,214건에서 지표 스크립트가 정답(설치·D1·D7·완주율·엔딩) 복원 | `--analytics`, `metrics.py` |
| 밸런스 | 전략 3종 × 1만 판: 연애 성사율 무작위 3.1% · 보통 20.8% · 잘하는 플레이 40.0% (2026-12-06 난이도 조정 전 29.3% · 55.5% · 75.7%) | `--runs 10000` |
| 관점 카드 (기획서 0-3) | 핵심 카드 4장 × 전략 5종 × 2,000판: 뒤집힘(그 선택지의 가장 흔한 결과와 다른 결과) 판당 1.04회, 단서를 읽는 전략의 반전율 53.9% = 무작위(21.3%)의 2.53배. 뽑힌 관점을 바꿔 끼워도 전략의 선택이 같은지 보는 숨은 관점 누출 검사 0건 (있으면 CI 실패, 관점을 몰래 읽는 가짜 전략은 잡히는지 함께 확인). 카드가 읽는 그녀 성향 조합 × 이력 전부를 따져 '늘 맞춤'이 모든 이력에서 이기는 프로필 0 (있으면 경고) | `--modes --runs 2000` |
| 그림 정렬 | 따로 생성한 표정 이미지를 기준 이미지에 자동 정렬, 합성 테스트에서 얼굴 위치 오차 0.5px 미만 | `import_private.py --selftest` |

아직 아닌 것: 카드는 24장(출시 목표 250장), Unity 화면은 IMGUI 디버그 UI, 실기기 진동·원격 팩 서버는 미확인 (아래 [검증 상태](#검증-상태)).
이 저장소에는 이미지 파일이 없다. 그녀 일러스트는 별도 비공개 저장소에 있고, 임시 그림은 코드(`tools/art/build_art.py`)로 생성한다
([그림](#그림-주인공은-액자-밖-졸라맨-그녀는-카드-안-일러스트)).

## 폴더

```
unity/                         ← Unity 6 프로젝트 (Hub에서 이 폴더를 연다)
  Packages/ ProjectSettings/   Unity 설정 (6000.3.30f1, Universal 2D, Newtonsoft 3.2.2)
unity/Assets/
  StreamingAssets/data/        ← 게임 데이터 전부 (JSON, 코드 수정 없이 콘텐츠 추가)
    manifest.json              파일 목록 (카드 팩·언어 추가 = 여기에 한 줄)
    config.json                주차·수치 범위·배율·판정·디렉터 설정
    her_gen.json               그녀 랜덤 생성 (성격5 × 상황4 × 연락4 × 사랑의 언어4 × 지뢰6 = 1,920, 숨은 3축: 예민한 것5 × 묻는 방식3 × 수습3)
    actions.json routines.json places.json items.json endings.json beats.json haptics.json
    cards/slice.json           슬라이스 카드 24장 (content/sheets에서 생성)
    strings/ko.json            한국어 문자열 ({her:이가} 같은 조사 자동 처리, content/sheets에서 생성)
    content.json               콘텐츠 버전 + 파일별 SHA-256 (원격 팩 기준점)
    remote.json                원격 팩 주소·서명 공개키·분석 전송 설정 (기본: 꺼짐)
  Scripts/Core/                ← 엔진 (UnityEngine 참조 없음, asmdef noEngineReferences)
    Data/   GameData(로더) · Defs(스키마) · Strings(문자열·조사)
    State/  GameState(세이브 가능한 전체 상태) · HerGenerator
    Rules/  Conditions(조건 해석기) · Rolls(d20 판정)
    Director/CardDirector     예약 → 필수 비트 → 선택 비트 → (아크 자리) → 가중치 뽑기
    Game/   GameSession(주간 흐름·효과·카드·행동·미리보기) · GameEvent
    Content/ContentManifest·ContentResolver  원격 팩 판단 (서명·minApp·버전·해시·바뀐 파일만)
    Analytics/AnalyticsMapper  게임 이벤트 → 분석 이벤트 (docs/ANALYTICS.md)
  Scripts/Stage/               ← 무대 (UnityEngine 참조 없음): 카드 안의 그녀 + 액자 밖의 주인공, 이벤트 → 반응
    Geometry   V2·Rgba·RectF·IPainter (선·원·둥근 사각형·글자 + 스프라이트·잘라 그리기·붓선)
    ArtAtlas   스프라이트 목록·기준점·소매 색·머리색 (Resources/Art + 있으면 Resources/ArtPrivate)
    Rig        졸라맨 관절 계산 + 포즈 목록 (대기·만세·좌절·스쿼트·통화·짐·박스·걷기·눕기·건배·손잡기)
    StickHero  주인공: 굵기가 변하는 붓선 팔다리(코드, 몸 단계 5개) + 얼굴·머리 5종·모자·소품(스프라이트)
    HerCard    그녀: 표정별 일러스트(비공개) 또는 임시 파츠 그림, 숨쉬기·깜빡임·말할 때 입 + 폰 채팅 + 커플 사진
    Figure     표정·외형 값 (Face, FigureLook, Palette)
    StageModel 게임 이벤트 → 동작·표정·하트/금 간 하트·장소 배경. 카드(위) · 액자 테두리 · 주인공(아래 왼쪽) 순서로 그림
  Resources/Art/               ← (git 제외) 임시 그림 PNG 123장 + sprites.json — tools/art/build_art.py가 생성, 규격은 docs/ART_SPEC.md
  Resources/ArtPrivate/        ← (git 제외) 그녀 일러스트, tools/art/import_private.py가 정렬해서 씀. 없으면 임시 그림으로 자동 대체
  Resources/Fonts/             ← Pretendard(본문·제목)·Jua(로고), SIL OFL, 한글 2,350자 서브셋
  Editor/ArtImportSettings     그림 임포트 설정 고정 (밉맵 없음·고화질 압축)
  Scripts/Unity/               ← Unity 연결부
    GameBootstrap              데이터 로드, 세션 보유, 이벤트 전달, 진동 재생, 자동 저장
    DataLoader                 StreamingAssets 읽기 (안드로이드 APK 내부 포함) + 검증된 다운로드 팩 우선
    ContentCache               원격 팩 백그라운드 다운로드 → 검증 → 다음 실행부터 적용
    AnalyticsService           익명 이벤트 기록 (기기 안 큐, 설정 시 묶음 전송, 끌 수 있음)
    Haptics/                   haptics.json 패턴 → iOS UIFeedbackGenerator / Android VibrationEffect
    Debug/DebugPlayUI          지금 바로 플레이할 수 있는 IMGUI 화면 + 미니게임 3종(연타·홀드·컷), 위쪽에 무대
    UiSkin                     한글 폰트 + 파스텔 둥근 버튼·말풍선·게이지 (텍스처는 실행 중 생성)
    ImguiPainter               IPainter의 IMGUI 구현 (스프라이트는 Resources/Art 또는 Resources/ArtPrivate에서 읽음)
  Plugins/iOS/LSHaptics.mm     iOS 네이티브 진동
  link.xml                     IL2CPP 코드 제거 방지
sim/                           밸런스 시뮬레이터 + 자체 테스트 (dotnet)
  CoreCheck/                   Core를 netstandard2.1 + C# 9로 컴파일 (Unity 호환 확인)
  UnityCheck/                  Unity 연결부를 UnityEngine 참조 DLL로 타입 체크 (에디터 없이)
tools/art/build_art.py         임시 그림 생성기: 코드 → SVG(art/src, git 제외) → PNG + sprites.json
tools/art/import_private.py    비공개 일러스트 가져오기: 배경 제거·표정 간 위치/크기 자동 정렬·깜빡임/입은 얼굴만 교체
tools/art/preview.py           파츠 겹쳐보기 시트
tools/fonts/subset_fonts.py    폰트 서브셋 + charset.txt (검사기가 문자열 글자 범위를 확인)
tools/unity_metas.py           새 파일의 .meta를 경로 기반 고정 GUID로 생성
content/sheets/                ← 카드·선택지·문자열 원본 (CSV 3개, 엑셀/구글 시트로 작성 가능)
tools/content/sheets.py        시트 → 게임 JSON 변환기 (행 단위 오류, 검사기 통과해야 씀) · xlsx 내보내기 · 왕복 검사
tools/content/pack.py          content.json 버전 · 서명 키 · 원격 팩 publish/verify
tools/analytics/metrics.py     D1/D7·완주율·엔딩·그만둔 카드·안 고르는 선택지
tools/validate.py              데이터 검사기 (+ 그림·폰트 범위 검사)
tools/check_all.sh             위 검사를 한 번에 (.github/workflows/checks.yml이 push마다 실행)
tools/requirements.txt         Python 도구 의존성
```

## 에디터 없이 바로 확인 (macOS · Linux · Windows)

.NET 8 SDK와 Python 3만 있으면 된다 (`pip install -r tools/requirements.txt`).
임시 그림을 만들려면 `rsvg-convert`(macOS: `brew install librsvg`)와 `unity/Assets/Resources/Fonts`의 폰트 설치가 필요하다.
`tools/check_all.sh`는 그림이 없으면 먼저 만든다.

```bash
tools/check_all.sh                                   # 검사기 + 자체 테스트 + 시뮬레이션 + 컴파일 체크 전부
cd sim
dotnet run -- --selftest                             # 결정성 · 세이브/로드 · 조사 · 1,920 조합 · 무작위 3,000판
dotnet run -- --runs 10000                           # 전략 3종 × 1만 판: 엔딩 분포, 카드 등장률, 판정 성공률
dotnet run -- --story 7 --policy casual              # 한 판을 대사·주사위·수치 변화까지 글로 출력 (관점 카드는 그날의 관점·결과 단계도)
dotnet run -- --modes --runs 2000                    # 관점 카드: 뒤집힘·반전율, 숨은 관점 누출 검사, 프로필 × 이력 전수 지배 검사 (기획서 0-3)
dotnet run -- --scenarios --runs 2000 --testers 10   # 지정 장면(테스트용 소나기 등): 관점 분포, 답마다 받을 결과, 테스터 N명 기준 기대 인원
dotnet run -- --story 3 --scenario rain_checked      # 지정 장면 한 판을 글로 출력
dotnet run -- --snapshots out                        # 포즈·표정·머리·옷 전부를 out/figures.png로
dotnet run -- --places out                           # 장소 5곳 × 화면 비율 2종을 out/places.png로
dotnet run -- --stage out --seed 7                   # 실제 한 판 + 엔딩 7종을 무대 그림으로 out/stage.png
                                                     #   (out/은 git 제외. --private-art를 붙이면 비공개 그림으로 그림)
python3 ../tools/art/build_art.py                    # 임시 그림 만들기 (Unity에서 열기 전에 한 번)
python3 ../tools/validate.py --verbose               # 데이터 검사 (오류가 있으면 종료 코드 1)
```

## Unity에서 열기

`unity/` 폴더가 그대로 Unity 6 프로젝트다 (Universal 2D 템플릿, Newtonsoft 패키지 포함).

1. Unity Hub에서 **Unity 6.3 LTS (6000.3.30f1)**을 설치한다. Android 빌드까지 하려면 Android Build Support(OpenJDK, Android SDK & NDK Tools) 모듈을 같이 고른다.
   다른 6000.3.x 버전으로도 열리지만 버전 변경 확인 창이 뜬다. 6000.0.x에서 6.3으로 올린 이유는 아래 "Unity 버전".
2. `git clone https://github.com/leejunyoung0610/survival_roguelike.git`
   → 저장소 폴더에서 `python3 tools/art/build_art.py`로 임시 그림을 만든다 (저장소에 그림이 없다. 위 "에디터 없이" 참고).
   그녀 일러스트가 있으면 `art_private/her/`에, 배경 일러스트가 있으면 `art_private/bg/`에 넣고 `python3 tools/art/import_private.py`
   (배경만: `--only bg`, 규격은 `docs/ART_SPEC.md` 4-1).
3. Unity Hub → **Add** → Add project from disk → 받은 저장소의 `unity/` 폴더를 고른다.
4. 프로젝트를 열고 **Play**. 씬에 아무것도 놓지 않아도 `GameBootstrap`과 `DebugPlayUI`가 자동으로 생긴다.
   - Game 뷰를 세로 해상도(예: 1080×1920)로 두면 휴대폰과 같은 배치로 보인다. 가로 화면에서는 가운데에 폰 폭 칼럼으로 표시된다.
   - 로그 탭: 판정 확률 보기, 숨은 정보 보기, 진동 끄기, 저장/불러오기.
5. 휴대폰 빌드: iOS는 `LSHaptics.mm`이 자동 포함되고, Android는 진동 권한이 자동으로 들어간다.
   진동은 에디터에서는 울리지 않는다 (실기기에서 확인).

### Android 테스트 APK (폰 테스트용)

```bash
tools/build_android.sh             # unity/Builds/Android/lovesurvival-test-c<콘텐츠 버전>-<시각>.apk (테스터용)
tools/build_android.sh --dev       # lovesurvival-dev-…apk (개발용, 디버그 버튼 포함)
tools/build_android.sh --install   # USB로 연결한 폰(USB 디버깅 켬)에 바로 설치
```

- **테스터에게는 test APK만 준다.** dev APK의 로그 탭에는 '숨김 정보'·'판정 확률'·'저장/불러오기'·'새 게임'이 있다.
  숨은 관점을 미리 보거나, 나쁜 결과 뒤에 불러오기로 되돌리면 폰 테스트 질문이 의미를 잃는다.
  두 빌드의 차이는 Unity의 Development 빌드 여부(`Debug.isDebugBuild`)뿐이고, 에디터에서는 항상 개발용처럼 보인다.

- 필요한 것: Unity 6000.3.30f1 + Android Build Support(OpenJDK, Android SDK & NDK Tools), Python 3, 첫 빌드 때만
  임시 그림용 `rsvg-convert`(macOS: `brew install librsvg`). 빌드하는 동안 에디터에서 이 프로젝트를 닫아 둔다.
- 에디터 메뉴로도 된다: **LoveSurvival ▸ Android 테스트 APK 빌드 (테스터용)** / **Android 개발 APK 빌드 (디버그 버튼)**
  (`Assets/Editor/BuildAndroid.cs`). IL2CPP + ARM64,
  세로 화면, 디버그 키 서명 APK. 앱 ID가 비어 있으면 테스트용 `dev.lovesurvival.slicetest`를 쓴다(출시 ID는 따로 정한다).
- **USB 케이블로 내 폰에 설치** (터미널 없이): **LoveSurvival ▸ 연결된 폰에 설치: 최신 테스터용 APK / 최신 개발용 APK**
  → `adb install -r`(세이브 유지) 후 실행. **폰 로그 저장 (Unity·크래시)** 는 이 앱의 줄만 `Builds/Android/phone-log-<시각>.txt`로,
  **폰에서 테스트 기록 가져오기** 는 끝 화면에서 저장된 '이번 판 기록'을 `Builds/Android/test_records/`로 가져온다.
  결과는 Console과 `Builds/Android/last_device_run.txt`에 적힌다 (`Assets/Editor/AndroidDevice.cs`, adb는 Unity Android 모듈에 들어 있는 것).
  폰 쪽 1회 준비: 휴대전화 정보 ▸ 소프트웨어 정보 ▸ 빌드번호 7번 탭 → 개발자 옵션 ▸ USB 디버깅 켬 →
  갤럭시(One UI 6+)는 보안 및 개인정보 보호 ▸ **자동 차단** 끔(켜져 있으면 USB 명령이 막힌다) → 케이블 연결 후 폰의 'USB 디버깅 허용'.
  다른 테스터에게는 파일로 test APK를 준다. 갤럭시는 자동 차단이 켜져 있으면 메신저·브라우저로 받은 APK 설치도 막는다.
- 폰 테스트 순서(기획서 현황 탭 판단 3): 자연스럽게 한 판 → 끝 화면의 **지정 장면** 버튼으로 같은 소나기 장면.
  지정 장면은 저장 슬롯을 건드리지 않고, 분석 이벤트도 `scenario_*`로 따로 남는다.
- 판이 끝나면 **이번 판 기록 (인터뷰용)**: 카드마다 고른 답, 관점 카드의 결과 단계와 그날의 관점, 그녀의 첫 대답.
  같은 내용이 폰의 앱 파일 폴더 `test_records/`(Android: `Android/data/<앱 ID>/files/test_records`)에 저장되고 복사 버튼도 있다.
- 입력 방식은 **Input Manager (Old)** 로 둔다 (Player Settings ▸ Active Input Handling). 지금 화면은 IMGUI(`OnGUI`)라서
  Input System 패키지만 켜면 폰 터치가 들어오지 않고, 'Both'로 두면 Android 빌드 때 경고 창이 뜬다.
  프로젝트를 열 때 Input System이 'Enable & Restart'를 물으면 **Don't Enable**. 화면을 uGUI나 UI Toolkit으로 옮길 때 Input System으로 바꾼다.

### Unity 버전

- 2026-12-06에 6000.0.53f1 → **6.3 LTS (6000.3.30f1)**. 53f1에는 Android 모듈이 없었고, Unity Hub가 53f1에 보안 경고를 붙인다
  (CVE-2025-59489, 6.0 계열은 6000.0.58f2에서 수정). 6.0 LTS 지원은 2026년 10월에 끝났고, 6.3 LTS는 2027년 12월까지 지원된다.
- 업그레이드로 바뀐 것: 패키지 (URP 17.0.4 → 17.3.0, Input System 1.14.0 → 1.20.1, Newtonsoft 3.2.1 → 3.2.2 등),
  Android 최소 SDK 23 → 25 (Android 7.1 이상). 게임 코드는 바꾸지 않았다.

자동 생성을 끄려면 씬에 `GameBootstrap`을 직접 두거나 `GameBootstrap.AutoCreate = false`.
다른 Unity 프로젝트에 엔진만 옮길 때는 `unity/Assets/Scripts`, `StreamingAssets`, `Plugins`, `link.xml`을 복사하고
Package Manager → **+** → Install package by name… → `com.unity.nuget.newtonsoft-json` (3.2.2)을 추가한다.
빠뜨리면 `JObject`/`JsonSerializer`를 못 찾는 오류가 수십 개 나온다.

## 그림: 주인공은 액자 밖 졸라맨, 그녀는 카드 안 일러스트

화면 위쪽은 **카드**(장소 배경 + 그녀)이고, 주인공은 카드 테두리 밖 왼쪽 아래에 서 있다. 그녀는 고퀄 일러스트, 주인공은 코드가 그리는
졸라맨인데, 둘을 같은 공간에 세우지 않고 "카드 안 / 액자 밖"으로 나눠서 그림체 차이를 연출로 만든다. 연애에 성공하면 커플 사진(폴라로이드)
안에 그녀 일러스트와 낙서 같은 주인공이 나란히 들어간다.

- **주인공** (`StickHero`): 팔다리는 코드가 굵기가 변하는 붓선으로 그린다. 외모 수치(운동·머리 손질로 오름)에 따라 선이 굵어지고(몸 단계 5개), 머리 5종은 모자를 써도
  모자 밖으로 보이는 실루엣으로 구분된다. 포즈·표정은 게임 이벤트에 반응한다.
- **그녀** (`HerCard`): 표정마다 통 이미지 한 장(`her_<프리셋>_<표정>.png`, 표정 10종 + "뭐 달라진 거 없어?" 카드용 변화 4종).
  숨쉬기·깜빡임·말할 때 입 움직임·호감도에 따른 거리감은 코드가 만든다. 친구·엄마·알바 사장 같은 다른 인물은 폰 채팅 화면으로 나온다.
- **비공개 그림과 임시 그림**: 그녀 일러스트는 별도 비공개 저장소에 두고 `art_private/`에 받아서
  `python3 tools/art/import_private.py`로 가져온다. 표정 이미지를 따로 생성하면 위치·크기가 조금씩 달라서 깜빡일 때 흔들리기 때문에,
  가져오기 도구가 실루엣으로 크기·위치를 맞춘 뒤 얼굴 부분을 위상 상관으로 소수점 픽셀까지 맞추고, 깜빡임·입 이미지는 얼굴 영역만
  기준 이미지에 덮는다. 비공개 그림이 없으면(이 저장소를 그대로 받은 경우, CI) 같은 자리에 임시 파츠 그림이 나온다.
- 같은 그리기 코드가 Unity(IMGUI)와 시뮬레이터(SVG → PNG)에서 돌아가서, 에디터 없이 `--snapshots`, `--places`, `--stage`로
  화면을 이미지로 뽑아 확인할 수 있다 (로컬 `out/`, 저장소에는 올리지 않음). 임시 그림은 AI가 생성했으므로 출시 시 스팀 AI 공개 대상이다.

- 그녀는 매 판 프리셋 5종 × 머리색·옷·액세서리가 랜덤 (`her_gen.json`의 `looks`). 일러스트가 있는 프리셋은 일러스트, 없으면 임시 그림.
- 카드에 `"scene": "hangang"`처럼 장소를 적으면 그 카드 동안 배경이 바뀐다 (고백 카드).

## 콘텐츠 추가 흐름

카드와 대사의 원본은 **시트**(`content/sheets/*.csv`, 또는 엑셀/구글 시트 한 파일)다. 자세한 표기법: `docs/CONTENT.md`.

1. `content/sheets`의 cards·choices 탭에 한 줄씩 쓴다. 조건·효과는 `affection>=40; flag:x`, `affection+5; remember:x` 같은 짧은 표기.
2. `python3 tools/content/sheets.py build content/sheets` — 틀린 칸은 "choices row 12 [effects]: unknown stat 'charm'"처럼 알려주고
   아무것도 쓰지 않는다. 통과하면 게임 JSON을 쓰고 콘텐츠 버전을 올린다.
3. `cd sim && dotnet run -- --runs 10000` — 새 카드가 실제로 나오는지, 엔딩 분포가 무너지지 않았는지 본다.
   관점 카드를 고쳤다면 `dotnet run -- --modes` — 숨은 관점 누출이 없는지(실패), 어떤 답이 한 성향의 모든 이력에서 이기지 않는지(경고) 본다.
4. (출시 후) `pack.py publish` → 정적 호스팅에 올리면 설치된 앱이 다음 실행부터 새 카드를 쓴다.

스키마 요약 (자세한 표는 기획서 19-1):

- 조건: `all/any/not`, `stat`·`counter` (+ `gte gt lte lt eq ne`), `week`, `stage`, `her` (+ `is`/`in`), `flag`, `notFlag`,
  `item`, `trait`, `routine`, `lastAction`, `lastPlace`, `memory`, `notMemory`, `beatDone`,
  `fact`·`impression` (내가 한 일 / 그녀에게 남은 인상, 횟수 비교 가능), `weather` (`rain` `checked` `umbrella` `chance`)
- 효과: 수치 이름(`affection` 등), `setFlag`, `clearFlag`, `remember`(+`slot`), `forget`, `addItem`, `useItem`, `schedule`,
  `setRoutine`, `addTrait`, `incr`, `setCounter`, `fx`, `haptic`, `reply`, `date`, `ending`, `endingCheck`, `tension`,
  `fact`, `impression`
- 선택지 유형: `safe`, `roll`(dc·mods·statMods·critMargin), `observe`, `minigame`, `branch`
- 선택지 태그: `affectionBy`(그녀 요소별 호감 가감), `love`(맞으면 얻는 호감 ×1.5), `mine`(맞으면 잃는 호감 ×2),
  `stance`(her / keep / own — 시뮬레이터 전략이 어느 쪽 답인지 읽음)
- 관점 카드(기획서 0-3): `modes` 탭에 그날의 관점(가중치 × 그녀 성향 × 내 이력, 표정 단서, '별 뜻 없음' 필수),
  `outcomes` 탭에 관점 × 선택지 결과(악화 / 봉합 / 반전 / 평범). 카드가 열릴 때 관점을 뽑아 세이브에 저장한다.

## 확장 지점

| 늘리고 싶은 것 | 고칠 곳 |
| --- | --- |
| 새 조건 종류 | `Core/Rules/Conditions.cs`의 `LeafKeys`와 `Leaf()` + `tools/validate.py`의 `COND_LEAVES` + `tools/content/sheets.py`의 표기 |
| 새 효과 종류 | `Core/Game/GameSession.Effects.cs`의 `ApplyEffects` switch + `validate.py`의 `EFFECT_KEYS` + `sheets.py`의 표기 |
| 그녀 프리셋 (일러스트) | `her_gen.json`의 `looks.preset`에 id 추가 + 비공개 저장소에 `her_<id>_<표정>.png` → `import_private.py` (`docs/ART_SPEC.md`) |
| 그녀 임시 외형 (머리·색·옷) | `her_gen.json`의 `looks` + 같은 id의 그림, 머리색은 `sprites.json`의 `hairColors`. 검사기가 누락을 잡음 |
| 분석 이벤트 | `Core/Analytics/AnalyticsMapper.cs` + `docs/ANALYTICS.md` + `tools/analytics/metrics.py` |
| 스토리 아크·달력 이벤트 | `ICardSource`를 구현해 `session.Director.ExtraSources`에 추가 |
| 새 미니게임 | 데이터의 `minigame.kind` + 화면 쪽 러너 + `validate.py`의 `MINIGAME_KINDS` |
| 새 수치 | `config.json`의 `startStats`·`statBounds`·`statPolarity`에 추가 (코드 수정 없음) |
| 관계 단계 | `config.json`의 `stages`, `stageAffectionMultiplier` |
| 언어 | `strings/<lang>.json` + `manifest.json`의 `strings` |

## 검증 상태

| 항목 | 상태 |
| --- | --- |
| 엔진 컴파일 (netstandard2.1, C# 9, 경고 0) | 확인 |
| Unity 연결부 타입 체크 (UnityEngine 2021.3 참조 DLL, 에디터·iOS·Android·2023+ 경로) | 확인 |
| 자체 테스트 9종 (무대 예외 0, 스프라이트 누락 0, 콘텐츠 팩 서명·변조·버전·해시) | 통과 |
| 그림 가져오기 정렬 (합성 그림에 크기 -4~+8%·위치 최대 22px 어긋남을 넣고 복원, 얼굴 위치 오차 0.34–0.44px) | 통과 |
| CI (GitHub Actions, push마다 `tools/check_all.sh`) | 설정됨 — 결과는 위 배지 |
| 시트 변환기 왕복 (내보내기 → 다시 만들기: 카드 20·문자열 342 동일, 정책 3종 × 500판 결과 동일) | 통과 |
| Python으로 서명한 팩을 C# 검증기로 확인, 변조하면 거부 | 통과 |
| 분석 지표 (가상 플레이어 데이터에서 D1·D7·완주율·엔딩을 정답과 같게 계산) | 통과 |
| 원격 팩 다운로드·분석 전송을 실제 서버/기기에서 | **미확인** (호스팅 주소·키 미설정, 기본 꺼짐) |
| 데이터 검사기 (그림 누락·폰트 글자 범위 포함) | 오류 0, 경고 0 |
| 카드 레이아웃(카드 안 그녀·액자 밖 주인공)을 Unity에서 직접 보기 | **미확인** (UnityEngine 참조 DLL 타입 체크와 시뮬레이터 렌더링까지만 확인) |
| 실제 Unity 에디터에서 실행 | Unity 6.3 LTS (6000.3.30f1), macOS: 프로젝트 업그레이드 후 컴파일 오류 0, Play에서 행동 2회 → 첫 카드까지 콘솔 오류·경고 0 (2026-12-06). 이전 슬라이스는 6000.0.53f1에서 실행 (2026-12-03) |
| Android APK 빌드 | 6000.3.30f1, IL2CPP·ARM64, 96.8MB, minSdk 25 · targetSdk 36 (2026-12-06). 실기기 설치·플레이는 **미확인** |
| 실기기 진동 | **미확인** |

참조 DLL 패키지에는 모바일 전용 `Handheld` 클래스가 빠져 있어서, 타입 체크용으로만 `sim/UnityCheck/MobileStubs.cs`를 쓴다 (Assets에는 넣지 않는다).

## 슬라이스 밸런스 (전략별 1만 판)

| 전략 | 연애 성사 | 완벽한 고백 | 조기 종료 | 억까(부정 카드)/판 |
| --- | --- | --- | --- | --- |
| 잘하는 플레이 | 40.0% | 5.3% | 0.4% | 6.1 |
| 보통 플레이 | 20.8% | 2.3% | 4.6% | 6.3 |
| 무작위 | 3.1% | 0.3% | 58.4% | 5.2 |

2026-12-06 첫 실기기 플레이에서 "연애가 너무 쉽다, 호감이 너무 쉽게 오른다, 억까가 없다"는 반응을 받고 조정했다.
조정 전(같은 시드 4천 판): 연애 성사 무작위 29.5% · 보통 55.1% · 잘하는 플레이 74.6%(완벽한 고백 25.6%), 억까 판당 약 2.1장.

- 썸 단계 호감: 오를 때 ×0.8(전 ×1.5), 떨어질 때 ×0.8×1.9 ≈ ×1.5 (`stageAffectionMultiplier`, `affectionLossMultiplier`). 매주 −5(전 −3).
- 고백: DC 25/23/24(전 18/15/16), 호감 보정 10당 +2(전 +1). 주사위 20이 나와도 DC에 못 미치면 대성공이 아니라 성공 (`dice.natCritNeedsDc`).
- 억까: 매주 최소 한 장 (`director.minNegativePerWeek`), 새 억까 카드 6장(c27~c32). 일부는 고백 판정에 기억으로 돌아온다.
- 한 주 카드 3장 → 4장 (한 판 12장 → 16장).
