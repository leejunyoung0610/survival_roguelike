# 연애 생존 시뮬레이터 — 버티컬 슬라이스 코드

남자 시점 연애 생존 시뮬레이터의 첫 코드다. 썸 4주(소개팅 다음 날 → 고백)를 카드 20장으로 끝까지 플레이할 수 있다.
게임 규칙은 Unity에 의존하지 않는 C# 엔진(`Core`)에 있고, Unity 화면과 밸런스 시뮬레이터가 **같은 엔진 코드**를 돌린다.

## 폴더

```
unity/                         ← Unity 6 프로젝트 (Hub에서 이 폴더를 연다)
  Packages/ ProjectSettings/   Unity 설정 (6000.0.53f1, Universal 2D, Newtonsoft 3.2.1)
unity/Assets/
  StreamingAssets/data/        ← 게임 데이터 전부 (JSON, 코드 수정 없이 콘텐츠 추가)
    manifest.json              파일 목록 (카드 팩·언어 추가 = 여기에 한 줄)
    config.json                주차·수치 범위·배율·판정·디렉터 설정
    her_gen.json               그녀 랜덤 생성 (성격5 × 상황4 × 연락4 × 사랑의 언어4 × 지뢰6 = 1,920)
    actions.json routines.json places.json items.json endings.json beats.json haptics.json
    cards/slice.json           슬라이스 카드 20장 (content/sheets에서 생성)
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
  Scripts/Stage/               ← 무대 (UnityEngine 참조 없음): SD 캐릭터 파츠 + 뼈대(컷아웃), 이벤트 → 반응
    Geometry   V2·Rgba·IPainter (선·원·둥근 사각형·글자 + 스프라이트·배경 자르기)
    ArtAtlas   스프라이트 목록·기준점·옷 색·머리색 (Resources/Art/sprites.json)
    Rig        SD 비율(약 2.3등신) 관절 계산 + 포즈 목록 (대기·만세·좌절·스쿼트·통화·짐·박스·걷기·눕기·건배·손잡기)
    Figure     SpriteFigure: 외곽선 팔다리(코드) + 옷·얼굴·눈 10종·입 8종·머리·모자·액세서리·소품(스프라이트)
    StageModel 게임 이벤트 → 동작·표정·하트/금 간 하트·장소 배경 그림. 호감도에 따라 그녀가 서는 거리
  Resources/Art/               ← 무대 그림 PNG 116장 + sprites.json (tools/art/build_art.py가 생성, 규격은 docs/ART_SPEC.md)
  Resources/Fonts/             ← Pretendard(본문)·Jua(제목), SIL OFL, 한글 2,350자 서브셋
  Editor/ArtImportSettings     그림 임포트 설정 고정 (밉맵 없음·고화질 압축)
  Scripts/Unity/               ← Unity 연결부
    GameBootstrap              데이터 로드, 세션 보유, 이벤트 전달, 진동 재생, 자동 저장
    DataLoader                 StreamingAssets 읽기 (안드로이드 APK 내부 포함) + 검증된 다운로드 팩 우선
    ContentCache               원격 팩 백그라운드 다운로드 → 검증 → 다음 실행부터 적용
    AnalyticsService           익명 이벤트 기록 (기기 안 큐, 설정 시 묶음 전송, 끌 수 있음)
    Haptics/                   haptics.json 패턴 → iOS UIFeedbackGenerator / Android VibrationEffect
    Debug/DebugPlayUI          지금 바로 플레이할 수 있는 IMGUI 화면 + 미니게임 3종(연타·홀드·컷), 위쪽에 무대
    UiSkin                     한글 폰트 + 파스텔 둥근 버튼·말풍선·게이지 (텍스처는 실행 중 생성)
    ImguiPainter               IPainter의 IMGUI 구현 (스프라이트는 Resources/Art에서 읽음)
  Plugins/iOS/LSHaptics.mm     iOS 네이티브 진동
  link.xml                     IL2CPP 코드 제거 방지
sim/                           밸런스 시뮬레이터 + 자체 테스트 (dotnet)
  CoreCheck/                   Core를 netstandard2.1 + C# 9로 컴파일 (Unity 호환 확인)
  UnityCheck/                  Unity 연결부를 UnityEngine 참조 DLL로 타입 체크 (에디터 없이)
art/src/                       무대 그림 원본 SVG (스크립트 출력, 편집용)
tools/art/build_art.py         임시 그림 생성기: SVG 파츠 → PNG + sprites.json
tools/art/preview.py           파츠 겹쳐보기 시트
tools/fonts/subset_fonts.py    폰트 서브셋 + charset.txt (검사기가 문자열 글자 범위를 확인)
tools/unity_metas.py           새 파일의 .meta를 경로 기반 고정 GUID로 생성
content/sheets/                ← 카드·선택지·문자열 원본 (CSV 3개, 엑셀/구글 시트로 작성 가능)
tools/content/sheets.py        시트 → 게임 JSON 변환기 (행 단위 오류, 검사기 통과해야 씀) · xlsx 내보내기 · 왕복 검사
tools/content/pack.py          content.json 버전 · 서명 키 · 원격 팩 publish/verify
tools/analytics/metrics.py     D1/D7·완주율·엔딩·그만둔 카드·안 고르는 선택지
tools/validate.py              데이터 검사기 (+ 그림·폰트 범위 검사)
tools/check_all.sh             위 검사를 한 번에
```

## 에디터 없이 바로 확인 (macOS · Linux · Windows)

.NET 8 SDK와 Python 3만 있으면 된다.

```bash
tools/check_all.sh                                   # 검사기 + 자체 테스트 + 시뮬레이션 + 컴파일 체크 전부
cd sim
dotnet run -- --selftest                             # 결정성 · 세이브/로드 · 조사 · 1,920 조합 · 무작위 3,000판
dotnet run -- --runs 10000                           # 전략 3종 × 1만 판: 엔딩 분포, 카드 등장률, 판정 성공률
dotnet run -- --story 7 --policy casual              # 한 판을 대사·주사위·수치 변화까지 글로 출력
dotnet run -- --snapshots out                        # 포즈·표정·머리·옷 전부를 out/figures.png로
dotnet run -- --places out                           # 장소 5곳 × 화면 비율 2종을 out/places.png로
dotnet run -- --stage out --seed 7                   # 실제 한 판 + 엔딩 7종을 무대 그림으로 out/stage.png
python3 ../tools/art/build_art.py                    # 그림 다시 만들기 (rsvg-convert 필요)
python3 ../tools/validate.py --verbose               # 데이터 검사 (오류가 있으면 종료 코드 1)
```

## Unity에서 열기

`unity/` 폴더가 그대로 Unity 6 프로젝트다 (Universal 2D 템플릿, Newtonsoft 패키지 포함).

1. Unity Hub에서 **Unity 6000.0.53f1**을 설치한다. 다른 6000.0.x 버전으로도 열리지만 버전 변경 확인 창이 뜬다.
2. `git clone https://github.com/leejunyoung0610/survival_roguelike.git`
3. Unity Hub → **Add** → Add project from disk → 받은 저장소의 `unity/` 폴더를 고른다.
4. 프로젝트를 열고 **Play**. 씬에 아무것도 놓지 않아도 `GameBootstrap`과 `DebugPlayUI`가 자동으로 생긴다.
   - Game 뷰를 세로 해상도(예: 1080×1920)로 두면 휴대폰과 같은 배치로 보인다. 가로 화면에서는 가운데에 폰 폭 칼럼으로 표시된다.
   - 로그 탭: 판정 확률 보기, 숨은 정보 보기, 진동 끄기, 저장/불러오기.
5. 휴대폰 빌드: iOS는 `LSHaptics.mm`이 자동 포함되고, Android는 진동 권한이 자동으로 들어간다.
   진동은 에디터에서는 울리지 않는다 (실기기에서 확인).

자동 생성을 끄려면 씬에 `GameBootstrap`을 직접 두거나 `GameBootstrap.AutoCreate = false`.
다른 Unity 프로젝트에 엔진만 옮길 때는 `unity/Assets/Scripts`, `StreamingAssets`, `Plugins`, `link.xml`을 복사하고
Package Manager → **+** → Install package by name… → `com.unity.nuget.newtonsoft-json` (3.2.1)을 추가한다.
빠뜨리면 `JObject`/`JsonSerializer`를 못 찾는 오류가 수십 개 나온다.

## 무대 (SD 캐릭터 · 파츠 + 뼈대)

캐릭터는 파츠 그림을 뼈대 위에 얹어 움직인다 (컷아웃 애니메이션). 팔다리는 코드가 외곽선과 함께 그리고,
옷·얼굴·눈·입·머리·모자·소품·배경은 스프라이트다. 같은 그리기 코드가 Unity(IMGUI)와 시뮬레이터(SVG → PNG)에서 돌아가서,
에디터 없이도 `--snapshots`, `--places`, `--stage`로 결과를 이미지로 확인할 수 있다.

지금 그림은 `tools/art/build_art.py`가 그린 **임시 그림**이다. 외주 그림으로 바꿀 때는 같은 id·캔버스·기준점으로 PNG만 바꾸면 되고
(`docs/ART_SPEC.md`), `StageModel`의 반응 규칙은 그대로 쓴다. 임시 그림은 AI가 그린 것이므로 그대로 출시하면 스팀 AI 공개 대상이다.

![포즈·표정·머리·옷](docs/figures.png)
![장소 5곳](docs/places.png)
![1주차 무대](docs/stage_week1.png)
![엔딩](docs/stage_endings.png)

- 그녀 머리 5종 × 색 4종 × 옷 4종 × 액세서리 4종이 매 판 랜덤. 머리는 흰색으로 그려서 실행 중에 색을 입힌다 (색 추가 = 데이터 한 줄).
- 카드에 `"scene": "hangang"`처럼 장소를 적으면 그 카드 동안 배경이 바뀐다 (고백 카드).

## 콘텐츠 추가 흐름

카드와 대사의 원본은 **시트**(`content/sheets/*.csv`, 또는 엑셀/구글 시트 한 파일)다. 자세한 표기법: `docs/CONTENT.md`.

1. `content/sheets`의 cards·choices 탭에 한 줄씩 쓴다. 조건·효과는 `affection>=40; flag:x`, `affection+5; remember:x` 같은 짧은 표기.
2. `python3 tools/content/sheets.py build content/sheets` — 틀린 칸은 "choices row 12 [effects]: unknown stat 'charm'"처럼 알려주고
   아무것도 쓰지 않는다. 통과하면 게임 JSON을 쓰고 콘텐츠 버전을 올린다.
3. `cd sim && dotnet run -- --runs 10000` — 새 카드가 실제로 나오는지, 엔딩 분포가 무너지지 않았는지 본다.
4. (출시 후) `pack.py publish` → 정적 호스팅에 올리면 설치된 앱이 다음 실행부터 새 카드를 쓴다.

스키마 요약 (자세한 표는 기획서 19-1):

- 조건: `all/any/not`, `stat`·`counter` (+ `gte gt lte lt eq ne`), `week`, `stage`, `her` (+ `is`/`in`), `flag`, `notFlag`,
  `item`, `trait`, `routine`, `lastAction`, `lastPlace`, `memory`, `notMemory`, `beatDone`
- 효과: 수치 이름(`affection` 등), `setFlag`, `clearFlag`, `remember`(+`slot`), `forget`, `addItem`, `useItem`, `schedule`,
  `setRoutine`, `addTrait`, `incr`, `setCounter`, `fx`, `haptic`, `reply`, `date`, `ending`, `endingCheck`, `tension`
- 선택지 유형: `safe`, `roll`(dc·mods·statMods·critMargin), `observe`, `minigame`, `branch`
- 선택지 태그: `affectionBy`(그녀 요소별 호감 가감), `love`(맞으면 얻는 호감 ×1.5), `mine`(맞으면 잃는 호감 ×2)

## 확장 지점

| 늘리고 싶은 것 | 고칠 곳 |
| --- | --- |
| 새 조건 종류 | `Core/Rules/Conditions.cs`의 `LeafKeys`와 `Leaf()` + `tools/validate.py`의 `COND_LEAVES` + `tools/content/sheets.py`의 표기 |
| 새 효과 종류 | `Core/Game/GameSession.Effects.cs`의 `ApplyEffects` switch + `validate.py`의 `EFFECT_KEYS` + `sheets.py`의 표기 |
| 그녀 외형 (머리·색·옷) | `her_gen.json`의 `looks` + 같은 id의 그림 (`docs/ART_SPEC.md`), 머리색은 `sprites.json`의 `hairColors`. 검사기가 누락을 잡음 |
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
| 시트 변환기 왕복 (내보내기 → 다시 만들기: 카드 20·문자열 342 동일, 정책 3종 × 500판 결과 동일) | 통과 |
| Python으로 서명한 팩을 C# 검증기로 확인, 변조하면 거부 | 통과 |
| 분석 지표 (가상 플레이어 데이터에서 D1·D7·완주율·엔딩을 정답과 같게 계산) | 통과 |
| 원격 팩 다운로드·분석 전송을 실제 서버/기기에서 | **미확인** (호스팅 주소·키 미설정, 기본 꺼짐) |
| 데이터 검사기 (그림 누락·폰트 글자 범위 포함) | 오류 0, 경고 0 |
| 스프라이트 무대·한글 폰트·새 UI를 Unity에서 직접 보기 | **미확인** (UnityEngine 참조 DLL 타입 체크와 시뮬레이터 렌더링까지만 확인) |
| 실제 Unity 에디터에서 실행 | Unity 6.0 (6000.0.53f1), macOS, Universal 2D 템플릿에서 오류 0으로 실행 확인 (2026-12-03) |
| 실기기 진동 | **미확인** |

참조 DLL 패키지에는 모바일 전용 `Handheld` 클래스가 빠져 있어서, 타입 체크용으로만 `sim/UnityCheck/MobileStubs.cs`를 쓴다 (Assets에는 넣지 않는다).

## 슬라이스 밸런스 (전략별 1만 판)

| 전략 | 연애 성사 | 완벽한 고백 | 조기 종료 |
| --- | --- | --- | --- |
| 잘하는 플레이 | 76.1% | 26.7% | 0% |
| 보통 플레이 | 54.8% | 9.5% | 0.1% |
| 무작위 | 25.6% | 2.0% | 9.7% |
