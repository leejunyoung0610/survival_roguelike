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
    cards/slice.json           슬라이스 카드 20장
    strings/ko.json            한국어 문자열 ({her:이가} 같은 조사 자동 처리)
  Scripts/Core/                ← 엔진 (UnityEngine 참조 없음, asmdef noEngineReferences)
    Data/   GameData(로더) · Defs(스키마) · Strings(문자열·조사)
    State/  GameState(세이브 가능한 전체 상태) · HerGenerator
    Rules/  Conditions(조건 해석기) · Rolls(d20 판정)
    Director/CardDirector     예약 → 필수 비트 → 선택 비트 → (아크 자리) → 가중치 뽑기
    Game/   GameSession(주간 흐름·효과·카드·행동·미리보기) · GameEvent
  Scripts/Stage/               ← 무대 (UnityEngine 참조 없음): 졸라맨 뼈대·포즈·얼굴·머리·옷, 이벤트 → 반응
    Geometry   V2·Rgba·IPainter (선·원·고리·둥근 사각형·글자 5개 도구)
    Rig        정면 졸라맨 관절 계산 + 포즈 목록 (대기·만세·좌절·스쿼트·통화·짐·박스·걷기·눕기·건배·손잡기)
    Figure     얼굴 9종 눈 × 8종 입, 뒤로 쓴 모자, 주인공 머리 5종, 그녀 머리 5종·옷 4종·액세서리, 관찰 변화
    StageModel 게임 이벤트 → 동작·표정·하트/금 간 하트·장소 배경. 호감도에 따라 그녀가 서는 거리
  Scripts/Unity/               ← Unity 연결부
    GameBootstrap              데이터 로드, 세션 보유, 이벤트 전달, 진동 재생, 자동 저장
    DataLoader                 StreamingAssets 읽기 (안드로이드 APK 내부 포함)
    Haptics/                   haptics.json 패턴 → iOS UIFeedbackGenerator / Android VibrationEffect
    Debug/DebugPlayUI          지금 바로 플레이할 수 있는 IMGUI 화면 + 미니게임 3종(연타·홀드·컷), 위쪽에 무대
    ImguiPainter               IPainter의 IMGUI 구현 (재질·셰이더·씬 오브젝트 없이 그림)
  Plugins/iOS/LSHaptics.mm     iOS 네이티브 진동
  link.xml                     IL2CPP 코드 제거 방지
sim/                           밸런스 시뮬레이터 + 자체 테스트 (dotnet)
  CoreCheck/                   Core를 netstandard2.1 + C# 9로 컴파일 (Unity 호환 확인)
  UnityCheck/                  Unity 연결부를 UnityEngine 참조 DLL로 타입 체크 (에디터 없이)
tools/validate.py              데이터 검사기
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
dotnet run -- --snapshots out                        # 졸라맨 포즈·표정·머리·옷 전부를 out/figures.png로
dotnet run -- --stage out --seed 7                   # 실제 한 판 + 엔딩 7종을 무대 그림으로 out/stage.png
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

## 무대 (졸라맨)

그림 파일 없이 코드로 그린다. 같은 그리기 코드가 Unity(IMGUI)와 시뮬레이터(SVG → PNG)에서 돌아가서,
에디터 없이도 `--snapshots`, `--stage`로 결과를 이미지로 확인할 수 있다.

![포즈·표정·머리·옷](docs/figures.png)
![1주차 무대](docs/stage_week1.png)
![엔딩](docs/stage_endings.png)

- 카드에 `"scene": "hangang"`처럼 장소를 적으면 그 카드 동안 배경이 바뀐다 (고백 카드).
- 나중에 진짜 그림(스프라이트·뼈대 애니메이션)으로 바꿀 때는 `StageModel`의 반응 규칙은 그대로 두고 그리는 쪽만 바꾸면 된다.

## 콘텐츠 추가 흐름

1. `cards/*.json`에 카드를 쓰고 `strings/ko.json`에 대사를 넣는다. (새 팩이면 `manifest.json`의 `cards`에 파일 추가)
2. `python3 tools/validate.py` — 없는 문자열, 오타 난 id, 아무도 안 켜는 플래그, 도달할 수 없는 카드 등을 잡는다.
3. `cd sim && dotnet run -- --runs 10000` — 새 카드가 실제로 나오는지, 엔딩 분포가 무너지지 않았는지 본다.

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
| 새 조건 종류 | `Core/Rules/Conditions.cs`의 `LeafKeys`와 `Leaf()` + `tools/validate.py`의 `COND_LEAVES` |
| 새 효과 종류 | `Core/Game/GameSession.Effects.cs`의 `ApplyEffects` switch + `validate.py`의 `EFFECT_KEYS` |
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
| 자체 테스트 7종 (무대: 무작위 300판 동안 매 단계 그려서 예외 0 포함) | 통과 |
| 데이터 검사기 | 오류 0, 경고 0 |
| 실제 Unity 에디터에서 실행 | Unity 6.0 (6000.0.53f1), macOS, Universal 2D 템플릿에서 오류 0으로 실행 확인 (2026-12-03) |
| 실기기 진동 | **미확인** |

참조 DLL 패키지에는 모바일 전용 `Handheld` 클래스가 빠져 있어서, 타입 체크용으로만 `sim/UnityCheck/MobileStubs.cs`를 쓴다 (Assets에는 넣지 않는다).

## 슬라이스 밸런스 (전략별 1만 판)

| 전략 | 연애 성사 | 완벽한 고백 | 조기 종료 |
| --- | --- | --- | --- |
| 잘하는 플레이 | 76.1% | 26.7% | 0% |
| 보통 플레이 | 54.8% | 9.5% | 0.1% |
| 무작위 | 25.6% | 2.0% | 9.7% |
