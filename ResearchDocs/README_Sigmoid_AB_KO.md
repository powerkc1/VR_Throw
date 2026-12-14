# Sigmoid A/B v1 — Quest 파일럿용 (2026-12-07)

## 구현
기반: `VR_Throw_MotionPattern_Prototype.zip`. Unity 6000.3.24f1 / XRI 3.3.2. 기존 프로젝트에 덮어쓰지 말고 별도 폴더에 압축을 푼다. 활성 빌드 씬은 `Assets/Scenes/TestMode_AB_2x2_Scenario.unity` 그대로다. `ThrowLogic`의 `VelocitySupportPushAlgorithm`에서 `Use Sigmoid`가 활성화되어 있으며 이전 두 방식은 코드상 보존한다. Sigmoid를 끄고 Use Motion Pattern을 켜면 이전 방향/예산 모드로, 둘 다 끄면 Gaussian/linear 모드로 전환된다. 이전 양방향 A를 정확히 복원하려면 Allow Downward Support도 켠다.

공통 S(x;c,w) = [tanh((x-c)/w) - tanh(-c/w)] / [1 - tanh(-c/w)], x>=0. 0에서 시작하고 중간에 가장 가파르며 상한으로 완만히 접근한다.
- A: 릴리즈 이전 250 ms에서 정상 위치 차분 속력의 최대값. `deltaAngle = 10 * S(peak;10.5,2)` (도). 9.84/11.11/12 m/s에서 각각 약 3.41/6.48/8.18도 요청. XRI native detach 완료 후 한 번만 상향 회전, 속력/수평 방위각 보존. 피치 보호 85도, 추적 커버리지 90% 및 유효 릴리즈 필요. 하향 보정 없음. 속력 증가에 따라 상향 보정이 증가한다는 가설은 아직 검증되지 않았다.
- B: 릴리즈 이후 정상 위치 차분 속력만 사용. q += s*tau*(exp(-t0/tau)-exp(-t1/tau)), tau=0.12 s. F(q)=17*S(q;0.30,0.12) m/s. 매 유효 샘플 F(q_new)-F(q_old)를 공의 현재 속도 방향으로 더한다. B에서 pre-release peak, A 결과, 목표 거리/Reference는 보정량 결정에 사용하지 않는다. 공의 현재 방향 및 유효성은 적용에 필요하다. 최대 500 ms, 0.5m/s 미만 3회 연속, 추적 손실/35 ms 간격 초과/20 m/s 초과, 충돌, 공 재파지/리셋, 포커스 손실 등 기존 종료/보호 조건 유지.
- 추가 보호: B의 샘플당 증가량을 100 m/s² * 실제 dt 이하로 제한한다. 제한으로 잘린 부분은 나중에 일괄 적용하지 않는다. 100은 과거 탐색에서 사용한 보호 후보이며 안전성/자연스러움이 입증된 값이 아니다. 17 m/s는 S자형 함수의 누적 추가 속력 상한이며 팔 최대 속력 제한은 아니다. 다만 실질 포화와 가속도 제한 때문에 12m/s 초과에서 반드시 15m 초과 도달한다는 보장은 없다.
- XRI 2 / 0.25 s, Grip, 공 물리, 타깃, Reference, 기존 랜덤화 및 Grab 자동 기록 모두 변경하지 않음. 거리나 Reference는 알고리즘 입력에 넣지 않는다. A0B0는 속도 쓰기 없음. A/B 독립 활성화.

## 빌드와 파일럿
1. Unity Hub에서 새 폴더 열기. Console 컴파일 확인. `Throw Research > Validate AB Prototype`, `Throw Research > Validate AB Distance Scenario` 실행. 메뉴 검증은 Editor가 필요해 제작 환경에서 실행하지 못했다.
2. Quest의 기존 `ThrowTelemetry/Trials`와 `Config` 백업. 동일 앱 ID이므로 앱 삭제/재설치 시 데이터 손실 가능. 기존 방식대로 Build And Run.
3. 기본 120회 설정 보존. 24회 파일럿은 `ResearchDocs/scenario_pilot_24.json`을 Quest의 `Application.persistentDataPath/ThrowTelemetry/Config/AB_2x2_Wall10/scenario.json`에 백업 후 교체 (일반 Android 경로 `/sdcard/Android/data/com.vrthrowresearch.vrthrow/files/ThrowTelemetry/Config/AB_2x2_Wall10/scenario.json`). `gt_references.json`은 변경하지 않는다. 기존 앱 설정이 있으면 우선 사용된다. 파일럿은 3거리 x 4조건 x 2회이며 기존 랜덤화 제약을 유지한다. 실제 팔 속력은 목표로 강제하지 않고 자연스럽게 투척한 뒤 로그로 확인한다.
4. 아래 참가자 반복 실행 절차를 따른다. 본실험 Grab 자동 기록 및 충돌 후 리셋 방식은 그대로 유지한다. 종료 후 새 Trials 세션 전체와 Config를 복사하여 분석. 실험 중 파라미터 변경 금지.

## 진단
`ab_metadata.json`: algorithmVariant=sigmoid_ab_v1, useSigmoid, 곡선 파라미터, peakSpeed/peakValid, requestedAngle/appliedAngle, baselineVelocity/initialVelocity, bWeightedPath, bCurveRequestedSpeed, addedSpeed, bAccelerationLimitedSpeed, bAccelerationLimitedSamples, 종료 사유. B 곡선의 요청량과 실제 적용량을 구분한다. 기존 bGain/bMaxAddedSpeed는 legacy 설정; Sigmoid에서는 effectiveBCap와 sigmoid 파라미터 사용.
`ab_push.csv`: 기존 11개 열 유지, 마지막에 weighted_path_m, curve_requested_cumulative_mps, acceleration_limited_cumulative_mps 추가. 위 제한이 강한 운동을 더 많이 잘라내는지 확인한다.

## 오프라인 확인 및 한계
기존 Data.zip 110개 유효 모션을 3속력×2방향 조건으로 시간 스케일링(660개), 원본 모션 28개 보류 검증. 속력/방향 차등 A1B1 벽 도달률 100/92.9/78.6%, 속력만 차등 100/100/71.4%. 속력/방향 차등의 평균 B 실제 누적 추가 속력 9.80/9.32/8.91 m/s(가속도 보호 제한 포함); 벽 도달 시행의 높이 2.25/2.97/4.14 m. 즉 일부 15m 미도달, 과도한 상향, 강한 운동의 B 누적량 감소가 남아 있다. 곡선은 합의한 초기값 그대로 적용했으며 이 결과로 최적이라고 할 수 없다. 12m/s 초과 도달 거리 검증은 미실시. 파일럿에서 실제 사용자 적응과 가속감도 확인해야 한다.
`sigmoid_replay_summary.txt`, `sigmoid_replay_results.csv`는 근사 물리 재생 결과이며 Unity 실측 아님. `replay_sigmoid.py`는 이전 오프라인 재생 도구를 확장한 것으로 `python replay_sigmoid.py /path/to/Data.zip --out replay_output` (numpy, pandas 필요). 원본 GT 특징 표는 이전 분석에서 사용한 `sigmoid_gt_features.csv`. 수직 평면/시작 높이 고정, XRI 초기 속도 근사, 실제 종료 구간 일부 추정, 바닥 먼저 충돌 시 페널티. 합성 모션은 사용자 행동 검증이 아님. 제작 환경에 Unity/Quest가 없어 실제 컴파일, 메뉴 검사 실행, APK 생성 및 기기 검증은 미실시.


## 참가자 반복 실행 (2026-12-14)
- 활성 AB 시나리오 씬의 ThrowTrialManager: Unrecorded Practice Throws=10, Allow Next Participant=true. 다른 씬의 기존 calibration은 변경하지 않는다. 연습 횟수는 빌드 전 Inspector에서 조절한다. 0으로 변경하면 기존 녹화 calibration으로 복귀한다.
- 앱을 시작하면 테스트 투척 A0B0 단계. XriBaselineThrowAlgorithm을 직접 사용하고 기존 XRI 설정은 유지한다. 공을 잡고 자연스럽게 던진다. 유효 충돌 후 기존 3초 간격으로 공을 되돌린다. 정상 연습 10회 후 자동 본실험 진입. 타임아웃, 영역 이탈, 취소는 횟수에 포함하지 않는다. 연습 중에는 Controller/Ball Recorder를 시작하지 않으며 Calibration 폴더, CSV, 시도 메타데이터를 만들지 않는다. 마지막 정상 연습의 최고 높이 및 릴리즈 위치에서 구한 기존 reference 시작 위치만 메모리에서 본실험 기준 궤적 생성에 사용한다(연습 원시 데이터 저장 없음).
- 본실험 준비 시 고유 timestamp/sessionUid 폴더를 생성한다. session.json에 participantId(P001, P002, ...), participantNumber를 기록하고 trial_metadata.json에도 participantId를 남긴다. 본실험 완료 후 session_completed.json을 생성한다. 기존 `block_XXX/attempt_XXX` 구조, Reference 및 랜덤화 스냅샷, A/B 진단 파일은 그대로 유지한다. 완료된 세션에서 오른손 A 버튼을 누르면 새로운 10회 연습부터 다시 시작하고 블록 순서를 새로 무작위화한다. 이전 세션의 파일은 변경하거나 삭제하지 않는다.
- 참가자 ID는 같은 기기/앱 데이터의 기존 참가자 manifest 최대 번호에 1을 더한다. 이전 버전에서 저장한 번호 없는 세션은 그대로 둔다. 본실험을 시작하지 않고 앱을 종료한 연습만의 세션에는 번호가 예약되지 않는다. 다른 기기에서는 동일 번호가 생길 수 있으므로 병합 시 sessionUid와 기기 정보를 함께 사용한다. 중단된 본실험 폴더는 남으며 완료 파일이 없다. 앱 삭제/데이터 초기화 시 기록 및 번호가 사라질 수 있으므로 설치 전 백업한다.
- Unity 메뉴: Throw Research > Validate AB Prototype, Validate AB Distance Scenario, CSV > Validate Session Directory Layout. 마지막 메뉴는 번호 할당 및 기존 폴더 보존 검증을 포함한다. 제작 환경에서 Unity 컴파일/Play Mode/Quest 실기기 검증은 수행하지 못했다. 첫 설치에서는 연습 중 Recorder 상태 및 파일 생성 여부, 두 연속 세션의 ID 및 데이터 보존을 확인한다.
