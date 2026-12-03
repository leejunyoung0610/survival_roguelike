# 아트 규격 (임시 그림 → 외주 그림 교체용)

무대 캐릭터는 **파츠 + 뼈대(컷아웃) 방식**이다. 코드가 관절 위치를 계산하고 (`Stage/Rig.cs`), 파츠 스프라이트를 그 위에 얹는다
(`Stage/Figure.cs`의 `SpriteFigure`). 그래서 그림을 바꿀 때 **같은 id, 같은 캔버스, 같은 기준점(pivot)** 으로 PNG만 바꾸면
코드는 그대로다.

- 지금 들어 있는 그림은 `tools/art/build_art.py`가 SVG로 그려서 PNG로 뽑은 **임시 그림**이다 (원본 SVG: `art/src/`).
- PNG 위치: `unity/Assets/Resources/Art/<id>.png`. 목록과 기준점: 같은 폴더의 `sprites.json` (스크립트가 생성).
- 이 그림은 AI(Claude)가 코드로 그렸다. 출시 빌드에 그대로 쓰면 스팀 AI 콘텐츠 공개 대상이다. 출시 전에 외주 그림으로 바꾸는 것을 전제로 한다.

## 스타일

| 항목 | 값 |
| --- | --- |
| 비율 | SD 약 2.3등신 (머리 반지름 0.33u, 1u = 300px) |
| 외곽선 | 따뜻한 진갈색 `#4A3230`, 6px (배경은 더 옅은 `#8C716A`, 3~4px) |
| 피부 | `#FFE9DD`, 볼터치 `#FF9CA0` + 빗금 3줄 |
| 눈 (그녀) | 큰 세로 타원 + 하이라이트 2개 + 바깥쪽으로 빠지는 속눈썹 |
| 눈 (주인공) | 졸라맨 계열의 작은 점 눈, 굵은 일자 눈썹 |
| 앞머리 | 시스루뱅 (끝만 갈라지는 잎 모양 가닥) |
| 주인공 상징 | 뒤로 쓴 빨간 스냅백 (`#E5483B`), 챙은 상대 반대쪽으로 |

## 캔버스와 기준점

| 그룹 | 캔버스 (px) | 기준점 | 비고 |
| --- | --- | --- | --- |
| head | 400 × 520 | (200, 200) = 머리 중심 | 얼굴은 x ±98, y −97…+88. 긴 머리는 y +240까지 |
| torso | 260 × 320 | (130, 200) = 엉덩이 관절 | 목 관절은 (0, −108). 어깨 ≈ (±36, −93) |
| prop | 파일마다 | 손이 잡는 곳 | 가구(테이블)는 바닥 접점(아래 가운데) |
| fx | 정사각형 | 가운데 | 하트, 깨진 하트, 반짝, 땀, 눈물, 화남, !, Z |
| bg | 1200 × 640 | (0, 0) | 바닥선 y = 540 (`ground` 0.844). 화면 비율에 맞춰 잘려서 쓰인다 → 중요한 것은 가운데 |

모든 스프라이트는 **오른쪽을 보는 방향**으로 그린다. 그녀는 코드가 좌우 반전한다 (포니테일·챙이 상대 반대쪽으로 가는 이유).

## 그리는 순서 (아래 → 위)

1. 그녀 뒷머리 `her_hair_<style>_back` (색 입힘)
2. 다리·신발 (코드: `sprites.json`의 `outfits` 색)
3. 목 `neck` → 상체 옷 `torso_<outfit>`
4. 옆으로 내린 팔 (코드), 손에 든 소품 `prop_*`
5. 머리: 모자 챙 → 얼굴 `<who>_face` → 눈 `<who>_eyes_<eyes>` → 입 `<who>_mouth_<mouth>[_lip]` → 볼터치 `blush`
   → 안경 → 앞머리 `her_hair_<style>_front` / `hero_hair_<style>` (색 입힘) → 머리 하이라이트 → 모자 `hero_cap` → 귀걸이·핀
   → 눈썹 `<who>_brows_<eyes>` (앞머리 위로) → 땀·눈물·화남
6. 머리 위로 든 팔 (만세·통화), 전화·잔

## 파츠 목록

| 종류 | id |
| --- | --- |
| 눈 (그녀·주인공 각각) | `dot happy closed half angry sad wide dizzy away love` |
| 입 (각각, 그녀는 `_lip` 판도) | `smile bigsmile flat frown o wavy grit pout` |
| 그녀 머리 | `long_straight long_wave bob ponytail short_cut` × `_front` / `_back` |
| 머리색 | 흰색·회색으로 그리고 실행 중에 곱하기로 색을 입힌다 → 데이터에 색만 추가하면 됨 (`Palette.HairColor`) |
| 주인공 머리 | `basic dandy twoblock perm disaster` |
| 옷 | `torso_casual feminine street minimal hero_hoodie` + `outfits`의 소매·바지·신발 색 |
| 액세서리 | `acc_earring acc_earring_big acc_glasses acc_hairpin her_scrunchie` |
| 소품 | `prop_phone phone_text book box bag_a bag_b glass pocket scissors table_cafe table_grill` |
| 배경 | `bg_default`(골목·편의점) `bg_cafe` `bg_restaurant`(고깃집) `bg_movie`(영화관 로비) `bg_hangang`(한강 밤) |

## 외주 PSD 규칙

- 레이어 이름 = 위 id. 같은 종류(예: 입 8종)는 그룹 하나에.
- 같은 그룹의 레이어는 **같은 캔버스·같은 위치**에 그린다 (교체해도 얼굴 위치가 안 흔들리게).
- 머리카락은 흰색~회색 명암 + 진한 외곽선으로 (실행 중 색 입힘). 하이라이트는 별도 레이어 `her_hair_highlight`.
- 내보내기: 레이어별 PNG, 캔버스 크기 그대로 (잘라내지 않음). 이후 `sprites.json`은 그대로 두거나 스크립트로 다시 만든다.
- 나중에 Unity 2D Animation(PSD Importer + Sprite Swap)으로 옮길 때도 이 레이어 구조를 그대로 쓴다.

## 폰트

`Resources/Fonts`: Pretendard(본문), Jua(제목·무대 글자). 둘 다 SIL OFL 1.1 (`OFL-*.txt` 동봉).
`tools/fonts/subset_fonts.py`가 KS X 1001 한글 2,350자 + 기호 + 현재 문자열에 쓰인 글자만 남긴다.
문자열에 이 범위 밖 글자가 들어오면 `tools/validate.py`가 잡는다.
