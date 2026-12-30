# Unity Integration Demo

독립적으로 만든 Unity 패키지 세 개(MVVM, Stat, RedDot)가 하나의 화면에서 맞물리는 것을 보여주는 데모입니다.
소재는 모바일 RPG 로비이고, 2026-12에 Platform Services의 기기 저장(local-file)을 연동해
저장된 로비 상태를 시작할 때 불러오도록 했습니다([저장과 복구](#저장과-복구-1관문)).

| 패키지 | 이 데모에서 맡은 역할 |
|---|---|
| [unity-stat-system](https://github.com/Frenil-client/unity-stat-system) | 캐릭터 능력치 보관, 상한 클램프, 변경 통지 |
| [unity-mvvm](https://github.com/Frenil-client/unity-mvvm) | 능력치/목록을 UI에 바인딩, 구독 수명 관리 |
| [unity-reddot-system](https://github.com/Frenil-client/unity-reddot-system) | 알림 집계와 배지 표시 |
| [unity-platform-services](https://github.com/Frenil-client/unity-platform-services) (cloudsave) | 진행 저장과 복구(기기 저장 local-file) |

소재를 RPG 로비로 잡은 이유가 있습니다. 세 패키지는 원래 모바일 RPG를 전제로 만들어졌고,
`StatId`는 공격력, 마력, 방어력을, `RedDotType`은 상점, 캐릭터, 퀘스트 메뉴 트리를 그대로 정의합니다.
그래서 이 데모는 **패키지가 정의한 용어를 번역 없이 쓰는** 예제가 됩니다.

---

## 핵심: 패키지끼리는 서로를 모른다

이 데모에서 가장 중요한 건 화면이 아니라 **결합이 어디에 있는가**입니다.

```
  Hero ──has──> Stat                          (stat-system)
                 │
                 │ event Changed(StatId, StatValue)   ← 순수 C# 이벤트
                 ▼
       StatObservableBridge                   ★ 데모의 Glue/
                 │
                 │ Observable<int>
                 ▼
       HeroCardViewModel ──> ObservableList<T>        (mvvm)
                 │                  │
                 │                  ▼
                 │            LobbyView ──> 카드 슬롯만 갱신
                 ▼
       LobbyRedDotBridge                      ★ 데모의 Glue/
                 │
                 │ SetCount(node, n)
                 ▼
           RedDotNode 트리 ──> 부모로 합계 집계 ──> 헤더 배지  (reddot-system)
```

`stat-system`은 `Observable`을 모르고, `mvvm`은 `Stat`을 모르며, `reddot-system`은 둘 다 모릅니다.
정확히 말하면 **한 패키지의 출력을 다른 패키지의 입력 타입으로 바꾸는 코드**가
[`Assets/Scripts/Glue/`](Assets/Scripts/Glue)의 두 파일뿐입니다.

이게 왜 중요하냐면, 각 패키지의 README가 "외부 의존 없는 드롭인"이라고 주장하기 때문입니다.
연결 코드를 패키지 안에 넣는 순간 그 주장이 깨집니다. 그래서 `Stat`은 UI 프레임워크를 모르는
순수 C# 이벤트만 발행하고, 그것을 `Observable<int>`로 옮기는 어댑터는 두 패키지를 **함께 쓰는 쪽**,
즉 이 데모에만 존재합니다.

---

## 왜 저장소를 합치지 않았나

세 패키지는 각각 `package.json`을 가진 독립 UPM 패키지입니다. 이 데모에서는 패키지별 버전과 배포 단위를 유지하고,
소비 프로젝트의 manifest에서 조합을 선택하도록 저장소를 분리했습니다.
모노레포에서도 독립 패키지 배포는 가능하지만, 여기서는 개별 저장소의 설치 경로까지 확인합니다.

기술적인 이유도 있습니다. Unity는 **패키지의 `dependencies` 필드에 git URL을 넣지 못합니다**
(레지스트리 버전만 허용). git URL을 쓸 수 있는 곳은 프로젝트의 `Packages/manifest.json`뿐이라,
현재의 git URL 배포 방식을 그대로 조합하려면 의존성을 선언할 **소비 프로젝트**가 필요합니다.
패키지를 레지스트리로 배포하는 구성은 이 데모의 범위 밖입니다.

덤으로, 이 저장소가 git URL로 세 패키지를 당겨오는 것 자체가 각 README에 적힌 설치 경로가
실제로 동작한다는 증명이 됩니다.

```json
{
  "dependencies": {
    "com.frenil.mvvm": "https://github.com/Frenil-client/unity-mvvm.git#v1.2.0",
    "com.frenil.stat-system": "https://github.com/Frenil-client/unity-stat-system.git#v3.0.0",
    "com.frenil.reddot-system": "https://github.com/Frenil-client/unity-reddot-system.git#v1.1.2",
    "com.frenil.platform-services": "https://github.com/Frenil-client/unity-platform-services.git?path=Packages/com.frenil.platform-services#cloudsave-v0.2.0",
    "com.frenil.platform-services.cloudsave": "https://github.com/Frenil-client/unity-platform-services.git?path=Packages/com.frenil.platform-services.cloudsave#cloudsave-v0.2.0"
  }
}
```

버전은 태그로 고정했습니다. 브랜치로 당겨오면 패키지를 고칠 때마다 데모가 조용히 깨집니다.

---

## 실행 방법

1. Unity 6 (6000.3.9f1)로 이 프로젝트를 엽니다 (패키지는 manifest에서 자동으로 받아옵니다)
2. TextMeshPro Essentials 임포트 창이 뜨면 **Import**를 누릅니다
3. `Assets/Scenes/LobbyDemo.unity` 를 열고 재생합니다

씬, 프리팹, 한글 폰트 에셋이 저장소에 포함되어 있습니다.
패키지 다운로드와 임포트가 끝나면 로비 씬을 재생할 수 있습니다.

### 화면 비율

`CanvasScaler`는 **너비 기준(match 0)** 으로 맞춥니다. 가로 폭이 항상 1080 단위로 고정되어
버튼과 카드 크기가 해상도와 무관하게 일정하고, 세로만 화면 비율만큼 늘거나 줄어듭니다.

그래서 세로 배치는 픽셀이 아니라 **비율로** 나눕니다.

```
┌──────────────────────────────┐
│ LOBBY                   ● 7  │  위 30%  TopSection
│ [강화][소환●4][보상●2][임무●1] │          헤더, 버튼, 로그
│ 로그 메시지                   │
├──────────────────────────────┤
│ 캐릭터 카드                   │  아래 70%  ListSection
│ 캐릭터 카드                   │           스크롤 목록
│ ...                          │
└──────────────────────────────┘
```

두 영역은 앵커로 잘라서 어떤 해상도에서도 30 : 70이 유지되고, 위 영역 안의 세 줄은
가중치로 남는 높이를 나눠 갖습니다. 고정 픽셀 높이를 주면 30%가 그보다 작아지는
종횡비에서 내용이 영역 밖으로 넘칩니다.

비율을 바꾸려면 씬의 `TopSection` / `ListSection` 앵커를 조정하면 됩니다.

### 한글 표시

`Assets/Fonts/`에 나눔고딕 원본, TMP 폰트 에셋, OFL 라이선스가 포함되어 있습니다.
일반적인 실행을 위해 새 폰트를 준비할 필요는 없습니다.
글자가 빠지면 TMP Settings의 기본 폰트와 각 텍스트의 폰트 참조를 확인합니다.
폰트를 교체하거나 문자를 추가했다면 에디터와 플레이어 빌드 양쪽에서 글리프를 확인합니다.

---

## 화면에서 확인할 수 있는 것

**강화** — 무작위 캐릭터의 능력치가 오릅니다. `Stat`이 값을 바꾸고 → 브리지가 `Observable`로 옮기고
→ 해당 카드의 숫자만 갱신됩니다. 동시에 강화 리포트가 쌓여 `보상` 버튼의 점이 올라가고,
일정 횟수마다 일일 임무가 완료되어 `임무` 버튼의 점도 올라갑니다.

능력치가 상한(999)에 도달하면 `Stat`이 클램프하고, **값이 바뀌지 않았으므로 통지도 발행되지 않습니다.**
UI는 아무 일도 하지 않고 로그만 "이미 최대치"로 바뀝니다. 변경이 없을 때 이벤트를 쏘지 않는
정책이 UI 갱신을 자동으로 줄여 주는 지점입니다.

**소환** — 목록에 카드가 하나 추가되고 버튼의 점이 하나 줄어듭니다.
`ObservableList`가 `Added` 델타 한 건만 발행하므로 기존 카드들은 다시 만들어지지 않고
새 슬롯만 생깁니다. 목록이 화면보다 길어지면 스크롤됩니다.

**보상** — 쌓인 기록(강화 리포트 + 임무 보상)을 팝업으로 보여줍니다. **여는 순간이 곧 확인**이라
그 버튼의 점이 바로 꺼집니다. 팝업은 오른쪽 위 `X` 또는 **바깥 어두운 영역을 클릭**하면 닫히고,
닫을 때 목록이 비워집니다. 닫는 방법이 둘이지만 ViewModel의 같은 메서드로 들어가므로
"어떤 경로로 닫으면 목록이 안 지워진다" 같은 어긋남이 생기지 않습니다.

**임무** — 완료된 일일 임무를 수령하면 **전 캐릭터에 축복이 걸립니다**(공격력 +10%, 수령할 때마다 중첩).
카드의 공격력과 전투력이 즉시 오르고, 수령 기록이 보상 목록에 남아 보상 버튼의 점이 켜집니다.
임무 버튼의 점은 꺼지고요 — 한 동작이 세 가지를 동시에 움직이는 지점입니다.

### 축복은 강화와 다르게 동작합니다

같은 "공격력이 오른다"인데 내부 경로가 다릅니다.

| | 강화 | 축복 |
|---|---|---|
| API | `AddBaseValue` | `AddModifier` |
| 성격 | 영구 | 붙였다 뗄 수 있음 |
| 되돌리기 | 안 됨 | 목록에서 빼고 기본값부터 재계산 |

축복을 중첩할 때 **이전 축복을 걷어내고 새 배율로 다시 겁니다.** 그래서 2중첩이
`620 × 1.1 × 1.1 = 750`이 아니라 `620 × 1.2 = 744`가 됩니다. 나중에 소환한 캐릭터에게도
같은 축복이 자동으로 적용되고요.

이게 stat-system이 v3.0.0에서 도입한 모디파이어 스택입니다. 기본값에 직접 더하고 빼는 방식은
상한 클램프와 만나면 값이 어긋나는데(더할 때 잘리고 뺄 때는 전액이 빠짐), 모디파이어는
원리적으로 그 문제가 없습니다.


### 레드닷이 어디에 붙어 있나

알림 세 종류가 **각각 다른 가지**에 들어가고, 합계는 트리가 만듭니다.

```
MainMenu ● 7          ← 헤더 배지 (합계)
├─ Shop      ● 4      └ ShopPackage       남은 소환권      → 소환 버튼
├─ Character ● 2      └ CharacterLevelUp  미확인 보상 기록   → 보상 버튼
└─ Quest     ● 1      └ QuestDaily        완료된 일일 임무   → 임무 버튼
```

각 알림은 **그것을 처리하는 버튼**에 점으로 붙습니다. 강화 버튼에는 점이 없는데, 알림을
만드는 쪽이지 처리하는 쪽이 아니기 때문입니다.

헤더 배지는 세 가지의 최상위 부모라 합계가 자동으로 올라옵니다. 배지 쪽에는 합산 코드가
한 줄도 없고 `RedDotNode`가 델타로 굴려 올릴 뿐입니다. 한 버튼의 점을 꺼도 헤더 숫자가
남아 있다면 다른 가지에 처리할 것이 남아 있다는 뜻이고, 이는 트리가 실제로 합산하고 있다는
증거이기도 합니다.

`Window ▸ RedDot ▸ Tree Debugger`를 열어 두면 재생 중에 어느 노드에 값이 들어가고
어떻게 부모로 올라가는지 실시간으로 보입니다.

---

## 저장과 복구 (1관문)

진행(영웅 목록과 기본 능력치, 임무 진행, 축복, 보상 기록, 미확인 수, 완료 임무)을 슬롯 `lobby`에 저장합니다.
저장 위치는 `persistentDataPath/PlatformServices/cloudsave/_guest/lobby.sav`이고 바로 전 저장은 `.bak`으로 남습니다.

### 시작 순서

부트스트랩이 로비 입력을 막고 저장을 먼저 불러온 뒤, 그 결과로 ViewModel을 만들어 화면에 주입합니다.
`LobbyView`는 `InjectableViewBase`라 스스로 ViewModel을 만들지 않으므로, 불러오기 전에는 버튼 리스너가 없습니다.
불러오는 동안 씬이 내려가면 아무것도 붙이지 않습니다.

| 불러오기 결과 | 처리 | 저장 |
|---|---|---|
| 저장 없음 | 새 게임 | 허용 |
| 정상 | 복원 | 허용 |
| 본 파일이 깨져 바로 전 저장에서 복원 | 복원하고 안내 띠 | 허용 |
| 본 파일과 백업 모두 깨짐 | 입력을 막고 "새로 시작" 버튼만 보임 | 누른 뒤 허용 |
| 파일은 정상인데 내용이 규칙에 맞지 않음 | 위와 같음. 새로 시작하면 기존 저장을 덮어씀 | 누른 뒤 허용 |
| 미래 형식, 변환 실패, 입출력 오류, 초기화 실패 | 새 게임으로 진행, 안내 띠 고정 | 이번 실행은 금지 |

### 저장 시점

소환, 강화 시도(값이 안 올라도 난수가 바뀌므로), 보상 팝업 열기와 닫기, 임무 수령 뒤에 저장합니다.
저장은 하나씩 하고, 저장 중에 온 요청은 하나로 합쳐 끝난 뒤의 최신 상태를 저장합니다.
최종 능력치와 전투력은 저장하지 않고 기본값과 축복 중첩만 저장합니다. 축복은 복원 뒤 한 번만 다시 겁니다.

### 저장 형식 v1의 계약

- payload 필드 이름, 소환 표의 순서와 초기값, 난수 알고리즘(xorshift32, 상태 하나 저장)이 형식의 일부입니다.
  하나라도 바꾸면 `LobbyDemoBootstrap.FormatVersion`을 올리고 이전 형식 변환을 등록합니다.
- `docs/fixtures/lobby_v1.sav`는 Windows 개발 빌드가 실제로 쓴 v1 저장이고, 테스트가 현재 코드로 읽습니다.
- 누락된 필드, 범위를 벗어난 값, 모르는 형식은 불러오지 않고 위 표대로 처리합니다. 보상 기록은 최근 100개까지 남깁니다.

### Windows 빌드 확인과 측정

개발 빌드 실행 인자로 같은 절차를 반복합니다(릴리스 빌드에서는 동작하지 않습니다).

| 인자 | 동작 |
|---|---|
| `-lobbydemo-smoke` | 소환 1회, 강화 4회 뒤 상태를 로그에 쓰고 종료 |
| `-lobbydemo-report` | 불러온 상태를 로그에 쓰고 종료 |
| `-lobbydemo-measure` | 임시 폴더 저장 서비스로 저장 비용을 재고 종료(실제 저장 폴더는 건드리지 않음) |
| `-lobbydemo-shot <경로>` | smoke, report와 함께 쓰면 종료 전 화면을 PNG로 남김 |

2026-12-18 Windows 개발 빌드(Unity 6000.3.9f1, 1280x720 창)에서 smoke로 소환과 강화를 자동 실행하고,
다시 실행해 영웅 수, 전투력, 보상 기록, 미확인 수, 완료 임무, 난수 상태가 같은 것을 확인했습니다.
캡처와 로그는 [`docs/gate1/`](docs/gate1)에 있습니다. 사람이 직접 눌러 보는 확인은 아직 하지 않았습니다.

측정은 임시 폴더 서비스에서 상태별 20회(모두 성공) 했습니다. 시간은 캡처, 직렬화, 저장 전체이고,
할당은 저장 코드 단독이 아니라 저장이 일어난 프레임 전체의 값입니다(저장 없는 프레임은 최대 2.5KB).

| 상태 | payload | 저장 1회 평균 | 최대 | 저장 프레임 할당 평균 |
|---|---:|---:|---:|---:|
| 빈 상태(영웅 2) | 166자 | 5.3ms | 10.7ms | 34KB |
| 최대(영웅 6, 기록 100) | 2,346자 | 5.8ms | 6.3ms | 127KB |

저장은 버튼 클릭 단위로만 일어나 지금은 줄이지 않았습니다. 클릭 프레임이 실제로 끊기는지는 프로파일러로 따로 봐야 합니다.

### 한계

- 파일은 임시 파일에 쓴 뒤 바꿔 끼웁니다. 저장이 끝나기 전에 종료하면 마지막 변경을 잃을 수 있고,
  강제 종료와 전원 차단에서 파일이 유지되는지는 검증하지 않았습니다.
- 입력 차단은 버튼 클릭이 무시되는 것까지 시험했습니다. 실제 포인터 레이캐스트 차단은 확인하지 않았습니다.
- PlayMode 테스트의 씬 다시 로드는 프로세스 재시작이 아닙니다. 재시작은 Windows 빌드 실행 두 번으로만 확인했습니다.
- Windows에서만 확인했습니다. Android, WebGL은 확인하지 않았습니다.
- 보상 기록은 화면 문구를 그대로 저장합니다. 문구를 바꾸면 이전 저장은 옛 문구로 보입니다.
- 사람이 직접 눌러 보는 확인은 아직 없습니다.

---

## 테스트

`Window ▸ General ▸ Test Runner`에서 EditMode 66개, PlayMode 5개.

EditMode는 Canvas도 GameObject도 만들지 않고 도메인, ViewModel, 브리지의 상태 흐름과 저장 왕복, 실제 파일 복구를 검증합니다.
PlayMode는 실제 씬을 임시 저장 폴더로 돌려 다시 로드 뒤 같은 상태, 불러오기 전과 손상 확인 전 버튼 클릭 무시,
불러오기 대기 중 씬 전환, 미래 형식 저장 보존을 확인합니다. 화면 배치, 폰트, 실제 포인터 레이캐스트는 검증 범위 밖입니다. 도메인과 ViewModel이 Unity에
의존하지 않기 때문인데, unity-mvvm이 ViewModel을 MonoBehaviour로 만들지 않은 이유가 정확히 이것입니다.

고정한 것: 소환이 `Added` 델타 한 건만 내는지, 능력치 변경이 브리지를 거쳐 올바른 값으로
도착하는지, 변화 없는 강화가 침묵하는지, 상한 클램프가 걸리는지, 세 알림 소스가 서로
독립적으로 오르내리는지, 축복이 기본값을 건드리지 않고 중첩 시 곱해지지 않는지,
`Dispose`가 `Stat.Changed` 구독을 실제로 푸는지.

---

## 자동화 현황과 다음 검증

현재 테스트는 Unity Test Runner에서 실행하며, 이 저장소에는 자동 테스트 워크플로와
헤드리스 테스트 프로젝트가 없습니다. 패키지별 CI 성공만으로 이 데모의 조합이 검증되지는 않습니다.

다음 단계는 현재 manifest에 고정된 패키지 버전으로 도메인과 브리지 테스트를 CI에서 실행하는 것입니다.
패키지 최신 버전과의 호환 확인은 고정 버전 회귀 검사와 별도로 구성할 계획입니다.
뷰 재사용과 팝업 입력은 Unity 실행 검증으로 남깁니다.

## 이 데모가 드러낸 것

패키지만 만들고 끝냈으면 못 찾았을 문제 셋이 통합 과정에서 나왔고, 모두 패키지 쪽을 고쳐
해결했습니다. 데모의 목적 중 하나가 이런 걸 찾는 것이라 과정을 그대로 적어 둡니다.

**1. `.meta` 파일 누락** (해결) — stat/reddot 패키지에 `.meta`가 하나도 없어, git URL로 설치하면
Unity가 immutable 폴더에 meta를 만들지 못해 **에셋 전체가 무시**됐습니다. asmdef도 임포트되지 않아
어셈블리 자체가 생기지 않았죠. 로컬 `Assets/` 복사로는 재현되지 않고 **UPM 설치에서만** 터지는
종류의 버그입니다.

**2. 초기화 순서 의존** (해결) — `RedDotIcon.OnEnable`이 `RedDotManager.Awake`보다 먼저 돌면
아이콘이 어떤 노드에도 연결되지 못한 채 죽었습니다. 트리를 첫 접근 시 스스로 구성하는
`RedDotTree`로 옮겨 순서라는 개념 자체를 없앴습니다.

**3. `ViewBase<T>`가 ViewModel 주입을 지원하지 않았다** (해결) — 제약이
`where TViewModel : ViewModelBase, new()`라, 생성자로 `Hero`를 받는 `HeroCardViewModel`은
타입 인자로 넣는 것조차 불가능했습니다. 목록 바인딩(`ObservableList`)은 정식 기능인데
정작 목록 **항목**의 View가 프레임워크 밖에 있는 상태였죠.

unity-mvvm에 `InjectableViewBase<T>`를 추가해 해결했습니다. `new()` 제약 없이 바깥에서
`Initialize(viewModel)`로 붙이고, 다시 호출하면 이전 구독을 먼저 풉니다.
`ViewBase<T>`가 그것을 상속하는 구조라 기존 코드는 그대로 동작합니다.
[`HeroCardView`](Assets/Scripts/UI/HeroCardView.cs)와
[`RewardPopupView`](Assets/Scripts/UI/RewardPopupView.cs)가 이제 프레임워크의 구독 수명
관리를 그대로 쓰며, 직접 짜던 `Bind`/`Unbind` 배관이 사라졌습니다.

---

## 구조

```
Assets/Scripts/
├─ Domain/            캐릭터, 보유 목록, 강화 (순수 C#, StatSystem만 사용)
│  ├─ Hero.cs
│  ├─ HeroRoster.cs            강화, 소환, 축복, 저장용 스냅샷과 복원
│  ├─ HeroRosterSnapshot.cs    저장 값과 검증
│  └─ XorShift32.cs            상태를 저장할 수 있는 난수
├─ Glue/              ★ MVVM, Stat, RedDot 사이의 결합이 존재하는 유일한 곳
│  ├─ StatObservableBridge.cs   Stat.Changed -> Observable<int>
│  └─ LobbyRedDotBridge.cs      Observable<int> -> RedDot 노드 카운트
├─ UI/
│  ├─ LobbyViewModel.cs         목록, 로그, 알림 수 (Unity 비의존)
│  ├─ HeroCardViewModel.cs      카드 하나의 파생 상태 (Unity 비의존)
│  ├─ LobbyView.cs              InjectableViewBase 상속(부트스트랩이 주입), ListChange 델타 처리
│  ├─ SaveStatusView.cs         불러오기, 손상 확인, 저장 실패 안내 띠
│  ├─ HeroCardView.cs           카드 프리팹의 표시 담당
│  └─ RewardPopupView.cs        보상 팝업 (X 버튼이나 바깥 클릭으로 닫기)
└─ Bootstrap/
   ├─ LobbyDemoBootstrap.cs     저장 불러오기, 판정, ViewModel 주입, 브리지와 저장 예약 연결
   └─ LobbyDevCommands.cs       개발 빌드 실행 인자(확인과 측정)
Assets/Scripts/Save/         저장 형식, 코덱, 불러오기 판정, 저장 예약 (cloudsave와의 연결)
Assets/Tests/  Assets/PlayModeTests/   EditMode, PlayMode 테스트
docs/fixtures/  docs/gate1/            v1 저장 고정 자료, Windows 빌드 확인 기록

Assets/Prefabs/  Assets/Scenes/   캔버스, 카드, 팝업 (저장소에 포함)
```

## 요구 사항

- Unity 6 (6000.3.9f1) — `ProjectSettings/ProjectVersion.txt` 기준. 패키지 자체는 Unity 2021.3 이상에서 동작합니다
- TextMeshPro — Unity 6에서는 `com.unity.ugui`에 포함되어 있습니다
