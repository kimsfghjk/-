# AGENTS.md — 냥락 (Nyangrak) 코딩 & 아키텍처 규범

이 프로젝트에서 코드를 작성·수정하는 모든 에이전트와 개발자는 아래 규칙을 반드시 준수합니다.

## 1. 하드코딩 금지 원칙 (No Hardcoding Policy)

1. **단일 진실원(Single Source of Truth) 필수 사용**
   - 셰이더 이름·키워드·프로퍼티 ID, FBX 본/오브젝트 이름, `Resources` 경로 접두사·초상화 키, TimeScale 키, 공통 테마 색상, 상점 기본 가격·효과, 콤보 공식, 단축키 표시 라벨은 반드시 `Assets/Scripts/Core/NyangrakConfig.cs` (`NyangrakShaders`, `NyangrakRigNames`, `NyangrakResourcePaths`, `NyangrakTimeScaleKeys`, `NyangrakColors`, `NyangrakGameplayRules`)를 참조합니다.
   - 같은 상수·문자열·공식을 두 개 이상의 파일에 복붙하지 마세요.
2. **수치·밸런스 파라미터 직렬화**
   - 데미지, 쿨타임, 반경, 스태미나, 무적/스턴 시간, 페이즈 임계값, 배너 지속시간, 구역 수 등 게임플레이 튜닝 수치는 메서드 내부 매직 넘버로 박지 말고 `[SerializeField]` / `public` 필드 또는 `ScriptableObject`로 노출합니다.
   - 직렬화 필드를 선언했으면 실제 로직에서 반드시 사용하세요 (죽은 필드 금지).
3. **UI 문자열과 로직 수치의 분리 금지**
   - UI 텍스트/배너/툴팁에 가격, 데미지 %, 콤보 보너스 %, 스턴 시간, 최대 소환 수, 단축키, 구간 번호를 적을 때는 리터럴로 직접 쓰지 말고 **실제 로직 상수·프로퍼티·메서드(`NyangrakGameplayRules.GetComboBonusPercent` 등)에서 동적으로 포맷**합니다.
4. **리소스/셰이더 로드 실패 시 무음 저하 금지**
   - `Resources.Load` 또는 `Shader.Find`가 `null`을 반환하면 폴백을 쓰더라도 최소 1회 `Debug.LogWarning` / `Debug.LogError`를 남겨 누락을 즉시 감지할 수 있게 합니다.
   - 런타임 `Shader.Find`로 로드하는 셰이더는 `ProjectSettings/GraphicsSettings.asset`의 `Always Included Shaders` 또는 에셋 직접 참조로 빌드 스트리핑을 방지합니다.
5. **공통 유틸리티 재사용 (복붙 금지)**
   - 동적 캐릭터/픽업 콜라이더 필터링은 `NyangrakCollisionFilter.IsDynamicActorCollider`를 사용합니다.
   - 적/보스 피격 데미지 플로팅 텍스트 티어는 `NyangrakDamageFeedback.GetDamageVisuals`를 사용합니다.
6. **절대 경로 및 OS 의존성 금지**
   - 로컬 드라이브 절대 경로(`C:\...`, `D:\...`)를 코드에 넣지 마세요.

## 2. Unity 6 프로젝트 필수 규칙

- **입력 시스템:** Unity 6 New Input System (`UnityEngine.InputSystem`)만 사용합니다. 레거시 `UnityEngine.Input` 사용 금지.
- **uGUI 폰트:** `FontHelper.GetKoreanFont()` (`NanumGothic-Bold.ttf`)를 사용하며, **컬러 이모지 금지** (BMP 기호 `★`, `⚡`, `▶`, `●`, `○`, `×`, `→`, `·`, `—`, `↑`, `↓`, `☠`만 허용).
- **Domain Reload Off 대응:** `EnterPlayModeOptions`로 Domain Reload가 꺼져 있으므로, 모든 `static` 캐시는 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`로 초기화합니다.
- **Unity 6.6 API:** `FindObjectsByType<T>()` (매개변수 없음) 사용 (`FindObjectsSortMode.None`은 CS0618 deprecated).
