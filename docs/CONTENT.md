# 콘텐츠 파이프라인 (기획서 19-3)

카드와 대사는 **시트가 원본**이다. 게임이 읽는 JSON은 시트에서 만들어지는 결과물이다.

```
content/sheets/cards.csv  choices.csv  modes.csv  outcomes.csv  strings.csv   ← 작성 (또는 한 파일 content/cards.xlsx)
        │  python3 tools/content/sheets.py build content/sheets
        ▼   행 단위 검사 → 실패하면 아무것도 쓰지 않음 (탭·행·칸을 알려줌)
        ▼   임시 폴더에서 tools/validate.py 통과해야 복사
unity/Assets/StreamingAssets/data/cards/*.json, strings/ko.json, manifest.json
        │  (자동) tools/content/pack.py manifest → content.json 버전 +1
        ▼
앱에 들어감 (bundled)  ── 또는 ──  pack.py publish → 정적 호스팅 → 설치된 앱이 다음 실행부터 사용
```

## 시트 쓰는 법

| 탭 | 한 줄 = | 주요 칸 |
| --- | --- | --- |
| cards | 카드 1장 | `pack id category stage tone speaker scene pool source trigger weight cooldown chance onShow text` |
| choices | 선택지 1개 | `card no type label requires effects dc statMods critMargin onSuccess onFail affectionBy love mine reply` |
| strings | 그 밖의 문자열 | `key ko note` (UI·스탯·그녀 설명·반응 대사 키 등) |

- 대사는 칸에 **한국어로 바로** 쓴다. `text_key`/`label_key`/`reply_key`가 비어 있으면 키를 자동으로 만든다 (`card.<id>.text`, `card.<id>.c<no>`).
- `no`는 1부터 빈틈 없이. 같은 카드의 선택지 순서다.
- 칸이 `{` 나 `[` 로 시작하면 JSON 그대로 쓴다 (`variants`, `observe`, `mods`, `minigame`, `branches`, `extra`는 항상 JSON).

### 조건 (`trigger`, `requires`)

`;`로 여러 개를 쓰면 전부 만족해야 한다. `|`는 "이 중 하나".

| 쓰기 | 뜻 |
| --- | --- |
| `affection>=40` `money>=20000` `stress<70` | 수치 비교 (`>= > <= < == !=`) |
| `counter.date>=2` `item.ring>=2` | 카운터·아이템 개수 |
| `item:letter_set` `trait:early_bird` | 갖고 있음 |
| `week:1-2` `week:3` | 주차 |
| `stage:some` `stage:some|dating` | 관계 단계 |
| `her.situation=grad` `her.mine=late|phone` | 그녀 요소 |
| `routine.night_call=daily|alt` | 루틴 설정 |
| `flag:x` `!flag:x` `memory:x` `!memory:x` | 플래그·기억 (있음/없음) |
| `lastAction:date` `lastPlace:restaurant` `lastPlace:cafe|movie` `beatDone:first_date` | 이번 주 행동·마지막 장소·지난 비트 |
| `fact:told_her_plans` `!fact:x` `fact.put_off_her>=2` `impression:rain_memory` | 사실(내가 실제로 한 일)·인상(그날 그녀에게 남은 느낌), 횟수 비교 |
| `weather:rain` `weather:checked` `weather:umbrella` `weather.chance>=30` | 이번 주 비·예보를 봤는지·우산을 챙겼는지·강수확률 |
| `any(flag:a; flag:b)` `all(...)` `not(flag:x)` | 묶기 |

### 효과 (`effects`, `onSuccess`, `onFail`, `onCrit`, `onCritFail`, `onShow`)

| 쓰기 | 뜻 |
| --- | --- |
| `affection+5` `money-30000` `tension+1` | 수치 변화 (없는 수치 이름은 오류) |
| `setFlag:x` `clearFlag:x|y` | 플래그 |
| `remember:x` `remember:x@permanent` `forget:x` | 그녀의 기억 |
| `addItem:ring` `addItem:ring*2` `useItem:ring` | 아이템 |
| `schedule:c12_card@2` | 2주 뒤에 카드 예약 (여러 번 쓰면 여러 개) |
| `setRoutine:night_call=daily` `addTrait:x` `incr:boss_annoyed` `incr:k+3` `setCounter:k=2` | 루틴·특성·카운터 |
| `fx:hearts` `haptic:pop` `reply:<문자열 키>` `date:cafe` `ending:friend_zone` `endingCheck` | 연출·데이트·엔딩 |
| `fact:put_off_her` `fact:a|b` `impression:friends_first` | 사실·인상 기록 (+1). 기록만 하고 아무 데서도 안 읽으면 경고, 읽는데 기록하는 곳이 없으면 오류 |

### 그 밖의 칸

- `affectionBy`: `contact.frequent+2; personality.tsundere-1` (그녀 요소별 호감 가감)
- `statMods`: `affection*0.1; looks*0.05` (판정 보정: 호감 10당 +1)
- `mods` (판정 보정, JSON): 그녀 요소·`flags`·`memory`·`items`·`traits`·`facts`·`impressions`별 가감.
  예: 고백 카드의 `"impressions": {"rain_memory": 2, "friends_first": -3}` — 반전으로 남은 인상이 고백 판정에 돌아온다
- `stance`: `her`(그녀에게 맞춤) · `keep`(선약을 지킴) · `own`(내 입장·내 방식). 시뮬레이터의 '늘 맞춤 / 늘 선약' 전략이 읽는다
- `topics` (카드): 스트레스 분류 (`config.json`의 `topics`). 관점 카드가 '악화'로 끝나면 같은 분류 카드가 한 주 동안 덜 뽑힌다
- `tier` (카드): `core` = 관점 표를 다 쓰는 핵심 카드 (기획서 0-3, 첫 빌드 12장 중 4~5장)

### 관점 카드 (`modes`, `outcomes` 탭 — 기획서 0-3)

카드가 열릴 때 그날 그녀 눈에 들어오는 것(관점) 하나를 뽑아 세이브에 저장한다. 플레이어는 관점을 모르고, 표정 단서만 본다.

| 탭 | 칸 | 뜻 |
| --- | --- | --- |
| modes | `card` `mode` `weight` | 관점과 기본 가중치 |
| | `requires` | 이 관점이 나올 수 있는 조건 (비우면 늘) |
| | `mods` | `her.sensitive=loyalty *3; fact.put_off_her>=1 *2.5; flag:dated_this_week *0.5` — 조건이 맞으면 곱한다 |
| | `face` | 표정 단서 (`neutral happy sad pout cold shy surprised angry`). 여러 관점이 같은 표정을 나눠 써야 단서가 정답이 되지 않는다 |
| | `plain` | `true` = '별 뜻 없음' 관점. 카드마다 하나는 반드시 있다 (검사기) |
| outcomes | `card` `mode` `no` | 관점 × 선택지 번호 |
| | `if` | 같은 관점 × 선택지에 여러 줄을 쓰면 위에서부터 처음 맞는 줄 (마지막 줄만 `if`를 비울 수 있다) |
| | `tier` | `worse`(악화) · `mend`(봉합) · `turn`(반전) · `plain`(평범) |
| | `effects` `reply` | 결과 효과와 그녀의 다음 말. 선택지 자체의 `effects`가 먼저 적용되므로 `if`의 `fact.said_whatever>=2`는 '이번까지 두 번'이다 |

검사기: 관점 × 선택지 칸이 다 채워졌는지, 모든 관점에서 '악화'인 선택지(경고), 읽히지 않는 사실·인상(경고), 기록되지 않는 사실·인상을
읽는 조건(오류). 시뮬레이터 `--modes`:
- 숨은 관점 누출(실패): 매 결정에서 뽑힌 관점을 다른 관점으로 바꿔 끼우고(표정을 읽는 전략은 같은 표정끼리) 같은 난수로 다시 고르게 한다.
  선택이 달라지면 플레이어가 볼 수 없는 것을 읽은 것이다. 관점을 몰래 읽는 가짜 전략이 잡히는지도 매번 확인한다.
- 지배(경고): 카드가 읽는 그녀 성향 조합 × 이력(사실·인상·플래그·예보·호감) 전부에서 '늘 맞춤'이 늘 이기는 성향을 알려준다.
  허용한 캐릭터 차이일 수 있으니, 그 성향에서 중요해야 할 이력을 바꿔 보고 사람이 판단한다. 어느 경우에도 최선이 아닌 선택지도 알려준다.

## 명령

```bash
python3 tools/content/sheets.py build content/sheets          # 시트 → 게임 데이터 (+ content.json 버전 올림)
python3 tools/content/sheets.py build content/cards.xlsx      # 엑셀/구글 시트에서 받은 xlsx로도 됨
python3 tools/content/sheets.py build content/sheets --check  # 검사만
python3 tools/content/sheets.py xlsx content/cards.xlsx       # 지금 데이터를 작성용 엑셀로 (탭 3개 + 표기법 탭)
python3 tools/content/sheets.py verify content/sheets         # 게임 JSON이 시트와 같은지 (check_all이 실행)
python3 tools/content/sheets.py roundtrip                     # 변환기 자체 검사: 내보내기 → 다시 만들기 → 같은지 + 시뮬 결과 같은지
```

## 원격 콘텐츠 팩 (앱 업데이트 없이 카드 추가)

서버를 직접 돌리지 않는다. 정적 파일 호스팅(GitHub Pages, S3/R2, Firebase Hosting 등)에 서명된 폴더를 올린다.

1. 한 번만: `python3 tools/content/pack.py keygen` — 비밀키는 `~/.lovesurvival/content_key.pem` (깃에 올리지 않음, 백업 필수),
   공개키는 `data/remote.json`에 들어가서 앱과 함께 배포된다.
2. `remote.json`의 `contentUrl`에 호스팅 주소를 넣고 앱을 빌드한다.
3. 콘텐츠를 고친 뒤: `sheets.py build` → `pack.py publish dist/content` → `pack.py verify dist/content` → `dist/content`를 업로드.

앱 동작 (`Unity/ContentCache.cs`, 판단 로직은 `Core/Content/ContentResolver.cs`):

- 실행 중 백그라운드로 `content.json` + `content.json.sig`를 받는다 → **서명 확인 → minApp 확인 → 버전이 더 높은지 확인**.
- 바뀐 파일만 내려받고, 나머지는 지금 가진 파일을 복사한다. 파일마다 SHA-256 확인.
- `v<N>.part`에 모은 뒤 이름 바꾸기 한 번으로 전환 → 중간에 끊겨도 반쯤 적용된 상태가 없다.
- 새 팩은 **다음 실행부터** 쓴다 (진행 중인 판의 데이터를 바꾸지 않는다). 실행할 때마다 서명·해시를 다시 확인하고,
  하나라도 틀리면 그 팩을 버리고 앱에 들어 있는 데이터로 돌아간다.
- 세이브에는 콘텐츠 버전이 같이 저장된다.

검증: 자체 테스트 9번 (변조된 manifest, 다른 키의 서명, 같은 버전, minApp, 바뀐 파일, 빠진 파일, 경로 조작, 바뀐 파일만 받는지),
그리고 Python으로 서명한 폴더를 C# 검증기로 확인 (`dotnet run -- --verify-pack dist/content`).
