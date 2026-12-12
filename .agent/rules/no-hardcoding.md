---
trigger: always_on
description: 냥락(Nyangrak) 프로젝트 하드코딩 금지 및 단일 진실원(SSoT) 준수 규칙
---

# 하드코딩 금지 규칙 (No Hardcoding Rule)

코드를 새로 작성하거나 기존 코드를 수정할 때 다음을 반드시 지킨다:

1. **공유 상수·공식은 `Assets/Scripts/Core/NyangrakConfig.cs`에만 정의하고 참조한다.**
   - 셰이더 이름/키워드/프로퍼티 ID → `NyangrakShaders`
   - FBX 본 이름/오브젝트명/털 스타일 키 → `NyangrakRigNames`
   - `Resources` 경로/초상화 키/폰트 경로 → `NyangrakResourcePaths`
   - TimeScale 요청 키 → `NyangrakTimeScaleKeys`
   - 공통 전투/VFX 테마 색상 → `NyangrakColors`
   - 상점 가격·효과, 콤보 배율 공식, 단축키 표시 라벨, F게이지 상한 → `NyangrakGameplayRules`
   - 동적 액터 콜라이더 필터 → `NyangrakCollisionFilter.IsDynamicActorCollider`
   - 적/보스 피격 티어 비주얼 → `NyangrakDamageFeedback.GetDamageVisuals`
2. **밸런스·타이밍·임계값은 메서드 내부 리터럴 대신 `[SerializeField]` 또는 `ScriptableObject`로 노출한다.**
   - 직렬화 필드는 반드시 실제 로직에 연결하여 죽은 필드가 생기지 않도록 한다.
3. **UI/배너/플로팅 텍스트에 수치나 단축키를 리터럴로 적지 않는다.**
   - 가격, 퍼센트, 스턴 시간, 콤보 보너스, 최대 부하 수, 구역 수, 단축키는 항상 실제 변수·상수·공식에서 동적으로 포맷팅한다.
4. **`Resources.Load` / `Shader.Find` 실패 시 조용히 삼키지 말고 경고/에러 로그를 남긴다.**
5. **입력은 `NyangrakInput` (`NyangrakInput.inputactions`)만 사용하고 `Keyboard.current`/`Mouse.current` 직접 참조를 금지한다.** UI 단축키 텍스트는 `NyangrakInput.GetDisplayLabel(...)`로 자동 동기화한다.
6. **상점·캠페인/보스 밸런스·오디오·VFX 텍스처/셰이더는 `Assets/Resources/Data/`의 ScriptableObject 에셋(`ShopCatalog`, `CampaignBalance`, `AudioLibrary`, `VfxTextureCatalog`)을 단일 데이터 소스로 사용한다.**
7. **월드 HP바는 `IWorldHealthBar` 인터페이스로 연동(리플렉션 금지)하고, 캐릭터/적/상호작용 오브젝트는 `NyangrakLayers` 표준 레이어를 사용한다.**
8. **OS 절대 경로나 중복 복붙 필터/테이블을 만들지 않는다.**
