# Throw Evaluation 사용 안내

개발 변경 이력과 방법·제한 사항은 [통합 개발 문서](../../../../DEVELOPMENT_HISTORY.md)를 참고한다. 아키텍처 기준은 [Handoff](../../../../VR_Throw_Architecture_Handoff.md)다.

## 실행

1. `Assets/Scenes/ThrowEvaluation.unity`를 열고 Play Mode에 진입한다.
2. Reference 입력란에 목표 Ball CSV 파일 경로를 넣고 Enter 또는 잠시 대기해 로드한다. 스위치는 목표 궤적 표시만 제어한다.
3. CSV Load 입력란에 상위 묶음 폴더 또는 단일 Attempt 폴더 경로를 넣는다. 각 Attempt에는 Controller CSV와 `trial_metadata.json`이 필요하다. 같은 ID의 Ball CSV는 Baseline 표시·비교용 선택 입력이다.
4. CSV Load는 검증 후 기존 Proposed를 재사용하거나 최종 Algorithm C(C′)와 기존 Unity 물리로 새 결과를 만든다. 기존 파일은 덮어쓰지 않는다.
5. 드롭다운은 개별 Attempt, Show All Trajectories는 묶음 전체를 표시한다. Replay는 현재 표시 대상의 기록을 재생하며 Reference는 정적이다.

## 알고리즘 연결

- 기본 `ProposedCThrowAlgorithm`은 구버전 C 구현을 대체한 C′의 공통 진입점이다. 기존 파일명과 GUID는 Scene 참조를 보존하기 위해 유지했다. 구버전 두 버튼·고정 추가 프레임 실행은 남기지 않았다.
- `ProposedReleasePointModel`과 `ProposedVelocityModel`은 `origin/main`의 `e927494` 원본이다. 기존 IThrowAlgorithm의 Begin/TryDecide/End에 연결하고 최종 ThrowDecision을 기존 ThrowBall에 전달한다.
- Evaluation Scene은 Ball, Motion History, 두 모델 참조가 연결되어 있다. Scene Builder도 같은 구성을 만든다. 향후 Live에서 같은 진입점을 사용하려면 해당 Scene의 동일 Ball/History를 연결한다. 이번 작업은 TestMode/Live 제어 코드를 수정하지 않았다.
- 평가 매니저는 특정 알고리즘의 클래스·임계값·추가 프레임을 검사하지 않는다. 선택된 IThrowAlgorithm을 호출하고, 선택적으로 IThrowHistoryRequirement와 IThrowAlgorithmDiagnostics를 사용한다.
- 다른 알고리즘을 실행하려면 Inspector의 Proposed Algorithm을 교체한다. 저장 결과 이름은 알고리즘별로 분리되지 않으므로 기존 Proposed를 별도로 보관/이동한 뒤 CSV Load로 재생성한다. 기존 파일은 자동 덮어쓰지 않는다.

## main 통합 시 프레임워크 기준

main의 2x2 제어 구조 대신 기존 `ThrowController → IThrowAlgorithm → ThrowBall`과 Grab Policy 구성을 유지한다. 관련 Ball/Input/History/Trial Manager 및 TestMode 연결도 검증된 로컬 버전으로 복구했다. C′ 원본 계산과 Evaluation은 그대로다. 팀원 A의 미병합 최신 Scene/입력 수정은 후속 병합 대상이다.

`FrameworkIntegrationChecks.Run`은 두 Scene의 스크립트·알고리즘/Recorder 참조와 Ball/Floor/Cube 물리 일치를 저장 없이 검사한다. C′/Replay 검사 진입점에서도 먼저 실행한다. 사용자 작업을 보존하기 위해 복제 프로젝트에서 실행한다.

## 조작과 평가

- 우클릭 드래그: 회전. 우클릭+WASD: 이동. Q/E: 하강·상승. Shift: 빠르게. Esc: 조작 해제.
- 오른쪽 평가의 앞 두 행은 개별 오차 또는 전체 보기의 Attempt별 평균이다. Precision은 개별 선택에서도 현재 묶음의 통계다.
- 평가 상세에서 유효 개수·비교 구간·좌표계 제한과 추정 Impact 내역을 확인한다. 추정 Impact는 별도 색상·토글·분리 점수 없이 일반 표시·평가에 포함된다.
- 전체 보기의 범례 Hover는 다른 종류를 서서히 투명하게 하며 계산·물리에 영향을 주지 않는다.

## 경로와 보존

- 기본 루트: `Application.persistentDataPath`.
- Capture 입력: `ThrowTelemetry/<Attempt 폴더>/`.
- 묶음 결과: `<묶음 폴더명>_Proposed CSV/<trial_id>_proposed_ball.csv`.
- 단일 결과: `ProposedTelemetry/<trial_id>_proposed_ball.csv`.
- 같은 PC의 기본 루트 예: `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw`.
- Reference는 접근 가능한 임의 위치의 단일 CSV다. metadata의 다른 PC 경로 대신 실제 파일 해시로 대응을 확인한다.

## 주의

현재 Capture의 확인된 부착 관계(상대 위치 0, 상대 회전 identity)를 재현해 Controller world 위치·회전을 Held Ball Pose로 공급한다. 최초 `xri_select=1`에서 알고리즘 입력을 시작하고, 이후 `xri_select=0`인 행도 알고리즘이 결정할 때까지 순차 공급한다. Baseline의 Held·release·flight·impact 기록은 알고리즘 입력이나 실행 조건으로 사용하지 않는다. attach 관계가 바뀌면 이 재현 방식도 갱신해야 한다. Controller의 시간 순서·유효 값 검사와 알고리즘 실패 처리는 유지한다.

실제 Impact가 없는 Proposed의 바닥 통과는 기존 조건을 만족할 때 평가용 메모리 결과에서 접촉점을 추정한다. 원본 CSV·실제 Recorder 충돌 여부·물리는 바꾸지 않는다. 실제 Impact가 있는 결과는 우선 사용한다.

TestMode 환경은 생성 시 복사한 별도 Scene이다. TestMode의 오브젝트 변경은 자동 반영되지 않는다. `Throw Research/Create Evaluation Scene From Capture`는 Evaluation Scene 전체 재생성이므로 기존 설정을 보존하는 환경 전용 갱신 명령으로 사용하지 않는다.

C′/공통 Replay 검사는 복제 프로젝트에서 `AlgorithmCReplayChecks.Run`으로 실행한다. `-attemptRoot`는 기존 10개 입력 묶음, `-extraAttemptRoot`는 추가 2개 입력을 선택할 묶음, `-validationOutput`은 Windows 경로 길이 제한을 넘지 않는 짧은 별도 검증 출력 경로다. 추가 묶음 전체도 검증·생성한다. 기존 정상 결과의 수치에 고정된 역사적 검사는 재생성 후 그대로 적용하지 않는다. 그 외 주요 진입점은 `EvaluationAttemptGroupChecks.Run`, `ReferenceCsvChecks.Run`, `FloorImpactAuditChecks.Run`이다. 일부 진단 도구는 실제 입력 경로와 기존 실험 폴더 구성이 필요하므로 실험 결과를 보호할 별도 출력 경로에서 실행한다. 자동 검사와 실제 입력·화면·XR·Player 빌드 검증은 구분한다.
