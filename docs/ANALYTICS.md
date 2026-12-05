# 분석 이벤트 (소프트 런칭 관문용, 기획서 20-3)

목적: 다음 날·7일 재방문율(D1/D7), 한 판 완주율, 어느 카드에서 그만두는지, 아무도 안 고르는 선택지.
그 이상은 모으지 않는다.

## 개인정보

- 식별자는 설치할 때 만든 **무작위 ID** 하나 (광고 ID·기기 ID·계정 없음).
- 기본은 **기기 안에만 쌓는다** (`persistentDataPath/analytics/queue.jsonl`, 최대 2MB).
  `remote.json`의 `analytics.enabled`·`endpoint`를 켠 빌드에서만 묶어서 보낸다 (POST, JSON 배열, 2xx면 지움).
- 로그 탭의 "통계 전송" 토글로 끌 수 있다 (끄면 기록도 안 함).
- 전송을 켜고 출시할 때는 개인정보처리방침에 수집 항목(아래 표)과 목적을 적어야 한다. 받는 서버가 IP를 남기는지도 확인할 것.

## 공통 필드

`ev` 이벤트 이름 · `ts` UTC 시각 · `install` 설치 ID · `installDay` 설치일(UTC) · `session` 세션 ID · `app` 앱 버전 · `content` 콘텐츠 버전

## 이벤트

| ev | 언제 | 필드 |
| --- | --- | --- |
| `session_start` | 앱 시작 | `platform` |
| `app_pause` | 앱이 백그라운드로 | |
| `run_start` | 새 판 | `her_personality her_situation her_contact her_love her_mine` |
| `run_resume` | 저장된 판 이어하기 | `week` |
| `week_start` | 주 시작 | `week affection stress money stamina looks` |
| `action` | 행동 | `week action option` |
| `card_shown` | 카드 등장 | `week card` |
| `choice` | 선택 | `week card index type` |
| `roll` | 판정 | `card outcome natural dc` |
| `minigame` | 미니게임 결과 | `kind score ok` |
| `date` | 데이트 | `week place reaction` |
| `mine_hit` / `love_hit` | 지뢰·사랑의 언어 | `week mine` / `week love` |
| `card_outcome` | 관점 카드 결과 (기획서 0-3) | `week card index mode tier` — `mode`는 플레이어에게 숨겨진 그날의 관점 |
| `run_end` | 엔딩 | `ending week affection stress money stamina looks` |
| `scenario_start` / `scenario_choice` / `scenario_outcome` / `scenario_end` | 지정 장면 테스트 (현황 탭 판단 3) | `scenario` + 위와 같은 필드. 지정 장면은 판이 아니라서 `run_*`·`card_shown`·`choice`를 남기지 않는다 (완주율·선택 분포에 섞이지 않게) |

게임 이벤트 → 분석 이벤트 변환은 엔진 쪽(`Core/Analytics/AnalyticsMapper.cs`)에 있어서 시뮬레이터도 같은 기록을 만든다.

## 지표 계산

```bash
python3 tools/analytics/metrics.py queue.jsonl              # D1/D7, 완주율, 엔딩 분포, 그만둔 카드, 거의 안 고르는 선택지
python3 tools/analytics/metrics.py queue.jsonl --json m.json
```

- Dn 재방문율 = 설치일 + n일에 접속한 설치 수 ÷ 설치일 + n일이 데이터 기간 안에 들어오는 설치 수
- 완주율 = `run_end` ÷ `run_start`

검증: `check_all.sh`가 시뮬레이터로 가상 플레이어 300명·21일치 기록(정답을 알고 만든 데이터)을 만들고,
`metrics.py --truth`가 설치 수·D1·D7·완주율·엔딩 분포를 정확히 다시 계산하는지 확인한다.
