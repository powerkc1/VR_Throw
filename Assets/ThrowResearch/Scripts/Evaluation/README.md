# Throw Evaluation 사용 안내

개발 변경 이력과 방법·제한 사항은 [통합 개발 문서](../../../../DEVELOPMENT_HISTORY.md)를 참고한다. 아키텍처 기준은 [Handoff](../../../../VR_Throw_Architecture_Handoff.md)다.

## 실행

1. `Assets/Scenes/ThrowEvaluation.unity`를 열고 Play Mode에 진입한다.
2. Reference 입력란에 목표 Ball CSV 파일 경로를 넣고 Enter 또는 잠시 대기해 로드한다. 스위치는 목표 궤적 표시만 제어한다.
3. CSV Load 입력란에 상위 묶음 폴더 또는 단일 Attempt 폴더 경로를 넣는다. 각 Attempt에는 대응하는 Controller/Ball CSV와 `trial_metadata.json`이 필요하다.
4. CSV Load는 검증 후 기존 Proposed를 재사용하거나 Algorithm C와 기존 Unity 물리로 새 결과를 만든다. 기존 파일은 덮어쓰지 않는다.
5. 드롭다운은 개별 Attempt, Show All Trajectories는 묶음 전체를 표시한다. Replay는 현재 표시 대상의 기록을 재생하며 Reference는 정적이다.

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

Held pose는 현재보다 과거인 기록 중 최대 40ms 이내를 사용한다. 정확한 Live 복원은 아니다. Baseline 비행 데이터나 미래 샘플을 알고리즘에 공급하지 않는다.

004·008의 바닥 통과는 평가용 메모리 결과에서 접촉점을 추정한다. 원본 CSV·실제 Recorder 충돌 여부·물리는 바꾸지 않는다. 실제 Impact가 있는 결과는 우선 사용한다.

TestMode 환경은 생성 시 복사한 별도 Scene이다. TestMode의 오브젝트 변경은 자동 반영되지 않는다. `Throw Research/Create Evaluation Scene From Capture`는 Evaluation Scene 전체 재생성이므로 기존 설정을 보존하는 환경 전용 갱신 명령으로 사용하지 않는다.

자동 검사는 복제 프로젝트에서 수행하며 주요 진입점은 `EvaluationAttemptGroupChecks.Run`, `ReferenceCsvChecks.Run`, `FloorImpactAuditChecks.Run`이다. 일부 진단 도구는 실제 입력 경로와 기존 실험 폴더 구성이 필요하므로 실험 결과를 보호할 별도 출력 경로에서 실행한다. 자동 검사와 실제 입력·화면·XR·Player 빌드 검증은 구분한다.
