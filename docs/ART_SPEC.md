# 아트 규격

화면은 **카드(장소 배경 + 그녀)** 와 **액자 밖 주인공** 두 층이다 (`Stage/StageModel.cs`의 `Paint`: 카드 → 액자 테두리 → 주인공 순서).

| 누구 | 방식 | 어디서 오나 |
| --- | --- | --- |
| 그녀 | 표정마다 통 일러스트 한 장 (비주얼 노벨 스탠딩) | 비공개 저장소 → `tools/art/import_private.py` → `Resources/ArtPrivate/` (git 제외) |
| 그녀 (일러스트 없을 때) | 임시 파츠 그림 (상반신 + 얼굴 파츠) | `tools/art/build_art.py` → `Resources/Art/` |
| 주인공 | 졸라맨: 팔다리는 코드가 붓선으로, 얼굴·머리·모자·소품은 스프라이트 | `tools/art/build_art.py` → `Resources/Art/` |
| 배경·이펙트·소품 | 스프라이트 | `tools/art/build_art.py` → `Resources/Art/` |

공개 저장소에는 이미지 파일을 두지 않는다. 임시 그림은 `build_art.py`가 코드로 그려서 만들고(SVG는 `art/src/`, PNG는 `Resources/Art/`,
둘 다 git 제외), CI와 `tools/check_all.sh`도 실행할 때 만든다. AI(Claude)가 코드로 그렸으므로 출시 빌드에
그대로 쓰면 스팀 AI 콘텐츠 공개 대상이다. 그녀 일러스트도 AI로 생성하면 같은 공개 대상이다.

## 1. 그녀 일러스트 (비공개 저장소)

### 파일

`art_private/her/her_<프리셋>_<표정>.png` — 프리셋 id는 `her_gen.json`의 `looks.preset` (지금 `a b c d e`).

| 표정 | 쓰이는 때 (`HerCard.Expression`) | 필수 |
| --- | --- | --- |
| `neutral` | 기본. **정렬 기준 이미지** | 필수 |
| `blink` | 기본 표정에서 3.7초마다 0.12초 | 권장 |
| `talk` | 대사 중 입 벌림 (neutral과 번갈아) | 권장 |
| `happy` `shy` `pout` `angry` `sad` `surprised` `cold` | 카드·선택 결과의 반응 | 권장 |
| `changed_hair` `changed_glasses` `changed_earring` `changed_lip` | "저 뭐 달라진 거 없어요?" 카드 (`her_gen.json`의 `observeParts`) | 권장 |

없는 표정은 neutral(또는 가까운 표정)로 대신하므로, neutral 한 장만 있어도 게임은 돈다.

### 그림 조건

- 세로 이미지 (예: 1024×1536), **투명 배경**. 흰 단색 배경이면 가져오기 도구가 지워 주지만, 흰 옷이 가장자리에 닿으면 같이 지워질 수 있다.
- 허리 위 상반신, 정면에서 살짝 왼쪽(주인공이 서 있는 쪽)을 본다. 머리 꼭대기가 잘리지 않게 위쪽에 여백.
- 같은 프리셋의 표정 이미지는 **같은 옷·같은 머리·같은 구도**. 위치·크기가 몇 % 어긋나는 것은 도구가 맞춘다.
- blink·talk는 눈·입 말고는 바뀌지 않아야 한다. 도구가 얼굴 영역(틀의 가로 30–70%, 세로 10–34%)만 neutral 위에 덮으므로
  머리카락 끝이 달라져도 화면에서는 안 흔들린다.

### 가져오기

```bash
python3 tools/art/import_private.py --preview /tmp/her_preview.png
```

1. neutral을 틀로 삼는다: 머리 꼭대기 = 이미지 위쪽, 머리 가운데 = 가로 가운데, 높이 1,400px. 기준점 = 위쪽 가운데.
2. 나머지 표정을 neutral에 맞춘다: 실루엣(위쪽 가중)으로 크기 0.90–1.10배·위치를 찾고, 얼굴 영역 위상 상관으로 소수점 픽셀까지 다듬는다.
3. blink·talk는 얼굴 영역의 바뀐 부분만 neutral에 덮는다.
4. 알파 정리: 작은 얼룩 제거, 투명 픽셀 밑에 색 번짐(확대·축소 때 검은 테두리 방지).
5. `Resources/ArtPrivate/<id>.png` + `sprites.json`을 쓴다. 보고서의 overlap이 0.90 미만이면 `!`, 0.80 미만이면 `✗` (구도가 너무 다름).

`--selftest`는 합성 그림에 크기·위치 어긋남을 넣고 복원되는지 확인한다 (CI에서 실행).

### 화면에서

카드 높이 = 이미지 높이의 70%가 보이게 맞추고, 기준점(위쪽 가운데)을 카드 가로 60% 지점에 둔다. 카드 밖은 잘린다.
호감도가 높을수록 조금 가깝게(최대 8% 크게) 보인다. 숨쉬기(세로 0.3% 늘었다 줄었다)·흔들림은 코드가 만든다.

## 2. 주인공 (졸라맨)

| 항목 | 값 |
| --- | --- |
| 팔다리 | 코드 (`StickHero.Paint`): 굵기가 끝으로 갈수록 가늘어지는 붓선, 선 색 `#2A2321` |
| 몸 단계 | `looks`(외모) 수치에 따라 5단계, 선 굵기와 어깨선으로 표현 |
| 머리 | `hero_head`(얼굴 원) → 눈 → 입 → 볼터치 → `hero_hair_<style>` → `hero_cap` → 눈썹 → 땀·눈물·화남 |
| 머리 모양 | `basic dandy twoblock perm disaster` — 모자를 써도 **모자 밖으로 나온 실루엣**으로 구분돼야 한다 |
| 모자 | 뒤로 쓴 빨간 스냅백: 챙 `hero_cap_brim`(머리 뒤), 몸통 `hero_cap`(머리 위, 머리카락이 뚫고 나오지 않게) |
| 캔버스 | 머리 파츠 400×520, 기준점 (200, 200) = 머리 중심, 머리 반지름 100px 기준으로 그림 |

## 3. 임시 파츠 그림 (그녀, 일러스트가 없을 때)

| 그룹 | 캔버스 (px) | 기준점 | id |
| --- | --- | --- | --- |
| head | 400 × 520 | (200, 200) = 머리 중심 | `her_face`, `her_eyes_<eyes>`, `her_mouth_<mouth>[_lip]`, `her_brows_<eyes>`, `her_hair_<style>_front/_back`, `blush`, `acc_*` |
| bust | 900 × 860 | (450, 240) = 머리 중심 | `bust_<style>`, 팔짱 판 `bust_<style>_crossed` (화남·삐짐) |

- 눈 `dot happy closed half angry sad wide dizzy away love`, 입 `smile bigsmile flat frown o wavy grit pout`
- 머리 `long_straight long_wave bob ponytail short_cut`, 옷 `casual feminine street minimal`
- 머리카락은 흰색·회색으로 그리고 실행 중에 곱하기로 색을 입힌다 (`sprites.json`의 `hairColors`). 소매 색은 `sleeves` (`null` = 맨팔)

## 4. 배경·이펙트·소품

| 그룹 | 캔버스 (px) | 기준점 | 비고 |
| --- | --- | --- | --- |
| bg | 1200 × 640 (일러스트는 1600 × 853) | (0, 0) | 카드를 덮도록 잘라 쓴다 (세로는 85% 지점 기준) → 중요한 것은 가운데. `default cafe restaurant movie hangang` |
| fx | 정사각형 | 가운데 | 하트, 깨진 하트, 반짝, 땀, 눈물, 화남, !, Z |
| prop | 파일마다 | 손이 잡는 곳 | `phone phone_text book box bag_a bag_b glass pocket scissors` |

배경은 그녀 일러스트와 그림체 차이가 크다. 출시 전에 배경도 같은 톤으로 바꾸는 것을 전제로 한다 (같은 id로 교체).

### 4-1. 배경 일러스트 (비공개 저장소)

`art_private/bg/bg_<장소>.png` — 장소는 `default`(빌라·편의점 골목) `cafe` `restaurant` `movie` `hangang`. 한 장씩 따로 넣어도 된다:
있는 장소만 일러스트로 바뀌고 나머지는 임시 그림 그대로다 (`ArtAtlas`가 같은 id를 덮어쓴다).

```bash
python3 tools/art/import_private.py --only bg --preview /tmp/bg_preview.png
```

- 가져오기 도구가 1.875:1(임시 그림 1200×640과 같은 비율)로 잘라 1600×853으로 저장한다. 원본이 더 세로로 길면(예: 1536×1024)
  아래쪽을 남기고 위를 더 자른다(세로 75% 지점 기준). 너비가 1,200px보다 좁으면 `!` 경고(확대돼서 흐려진다).
- 화면의 카드는 20:9·19.5:9 폰에서 1.30:1, 16:9 폰에서 1.58:1이라 **가로 가운데 69–84%만 보인다.** `--preview` 이미지에 빨간 틀(1.30:1)과
  파란 틀(1.58:1)로 표시된다. 장소를 알아보게 하는 것(간판 모양, 강, 스크린)은 빨간 틀 안에 둔다.
- 그녀는 카드 가로 60% 지점을 중심으로 서고 아래쪽이 잘린다. 그 자리는 비워 둔 배경이 낫다 (사람 없음, 큰 물건 없음).
- 사람·글자 없음. 간판 글씨는 생성 그림에서 깨지기 쉬우니 모양만 있게 한다.
- 그녀 일러스트보다 조금 흐리고 채도 낮게: 인물이 앞으로 떠 보여야 한다. 생성 프롬프트는 기획서 '그림 작업' 탭에 있다.
- `tools/build_android.sh`는 `art_private/bg/`에 manifest보다 새 PNG가 있을 때만 배경을 다시 가져온다.

## 5. 폰트

`Resources/Fonts`: Pretendard(본문·제목·무대 글자), Jua(로고만 — 서브셋에 `·` `→` `…`이 없어서 문자열에는 안 쓴다). 둘 다 SIL OFL 1.1.
`tools/fonts/subset_fonts.py`가 KS X 1001 한글 2,350자 + 기호 + 현재 문자열에 쓰인 글자만 남긴다.
문자열에 이 범위 밖 글자가 들어오면 `tools/validate.py`가 잡는다.
