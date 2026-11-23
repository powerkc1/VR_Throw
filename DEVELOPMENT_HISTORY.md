# VR Throw 개발 변경 이력

정리일: 2026-11-01 · 대상: `feature/throw-data`의 Evaluation 작업.

작업 보고서와 GPT 동기화 문서를 통합한 기록이다. 영문 중복 설명, 반복 로그, 모든 Attempt의 원시 수치, 철회한 임시 구현의 세부사항은 생략했다. 날짜는 기존 보고서·커밋·대화를 기준으로 하며 같은 날의 변경은 작업 순서대로 묶었다. 과거 상태를 현재 기능으로 해석하지 않는다.

아키텍처 기준은 별도의 `VR_Throw_Architecture_Handoff.md`다. 이 문서는 그 기준을 대체하지 않는다.

## 2026-10-09 — 단일 Evaluation Scene과 순차 Replay 기반 구성

1. **무엇을 수정했는가:** `ThrowEvaluation.unity`에 Controller 입력 재생, Proposed 발사·저장, Baseline Ball CSV 표시를 연결했다. Manager·ReplayAdapter·Ball 로더·궤적 데이터·시각화 컴포넌트를 구성했다.
2. **왜 수정했는가:** 알고리즘 실행과 결과 관찰을 한 Scene에서 연속 수행하기 위해서다.
3. **이론이나 방법:** 기존 `IThrowAlgorithm → ThrowDecision/ThrowState → ThrowBall → Rigidbody`를 재사용한다. 현재 Controller 행만 Motion History에 공급하고, Baseline은 Capture Ball CSV를 그대로 읽는다. 비행은 Release→Regrab 또는 Release→Impact 단위로 구분한다.
4. **조건·제한 사항:** XRI 투척을 재구현하지 않는다. Controller 위치를 공 위치로 대체하지 않으며 미래 샘플을 알고리즘에 전달하지 않는다. 초기 샘플은 Held pose 근거가 부족해 Proposed 실행이 제한됐다. 시험용 TestBacktrack 알고리즘 연결은 연구 알고리즘 구현과 구분했다.

## 2026-10-09~12 — 카메라·재생 공·마커 관찰 방식 보완

1. **무엇을 수정했는가:** 측면·대각선·임시 사용자 시점, 휠 줌, 바닥과 수평인 사용자 시점, 기록 위치를 따라 움직이는 재생 공을 보완했다. Release 구는 어둡게 표시하고 움직이는 공은 재생 중에만 보이게 했다.
2. **왜 수정했는가:** 카메라 전환 미적용, 느린 줌, HMD 기울기에 따른 화면 기울어짐과 궤적 가독성 문제를 개선하기 위해서다.
3. **이론이나 방법:** 사용자 시점은 첫 HMD 위치를 참고한 고정 관찰 시점이며 좌우 기울기를 제거했다. 재생은 저장된 세계 좌표를 따르고 물리를 다시 계산하지 않는다. 당시 완료 비행만 선으로 표시하고 Impact는 반 구로 표시했다.
4. **조건·제한 사항:** 실제 HMD 시점 재생은 아니다. 당시 고정 시점 버튼과 반 구 마커는 이후 자유 카메라와 평면 마커로 대체됐다. Controller–Ball 개발용 추정 attach 작업은 사용자 요청으로 취소했으므로 현재 기능으로 간주하지 않는다.

## 2026-10-19 — 원격 main 병합과 파일 경로 확인

1. **무엇을 수정했는가:** 원격 main의 팀원 제공 Algorithm C 소스를 현재 작업공간에 병합했다. 이 단계에서는 TestMode와 Evaluation의 알고리즘 연결을 바꾸지 않았다.
2. **왜 수정했는가:** 팀원 작업과 로컬 Evaluation 작업을 통합하고 실제 저장·입력 위치를 구분하기 위해서다.
3. **이론이나 방법:** Capture 자동 저장과 저장소의 `Assets/ThrowResearch/ThrowData/Test/` 샘플을 구분했다. 별도의 개발용 Proposed 파일도 연구 결과와 구분했다.
4. **조건·제한 사항:** Assets의 샘플 파일을 누가 어떤 복사 절차로 옮겼는지는 Git만으로 확정하지 못했다. 알고리즘 파일 병합만으로 Replay 실행·Held pose 복원이 완성된 것은 아니었다.

## 2026-10-24 — 작업 1: Attempt 입력 검증과 시간 대응

1. **무엇을 수정했는가:** Attempt 폴더의 Controller/Ball CSV와 `trial_metadata.json`을 읽고 ID·형식·상태를 검증했다. 기존 개별 CSV 입력도 유지했다.
2. **왜 수정했는가:** Inspector의 고정 샘플 경로와 실제 실험 Attempt 입력을 구분하고, 서로 다른 기록 주기를 가진 두 CSV를 안전하게 연결하기 위해서다.
3. **이론이나 방법:** Controller 시간 이하의 가장 최근 Held Ball pose만 대응시킨다. 최대 지연은 0.04초이며 보간·외삽·미래 pose 사용은 하지 않는다. 초기 pose 없음·상태 불일치·지연 초과를 따로 보고한다.
4. **조건·제한 사항:** Controller와 Ball의 `time`은 같은 실행의 초 단위이며, 단위가 다른 것이 아니라 샘플 시각과 주기가 다르다. `frame` 번호로 맞추지 않는다. 40ms는 기술적 제한이지 연구적으로 검증된 정확도 기준이 아니다. 실제 10개 입력의 원본 해시 보존과 Play Mode 검사를 통과했다.

## 2026-10-24~25 — 작업 2: Algorithm C 실행과 Proposed CSV 생성

1. **무엇을 수정했는가:** Evaluation의 알고리즘을 Algorithm C에 연결하고, Release 경계 행 공급·Cancel·필요 History 길이·물리 발사·결과 저장을 완성했다. 실제 10개 Attempt 모두 발사와 CSV 생성에 성공했다.
2. **왜 수정했는가:** 기본 투척의 `xri_select=0` 경계에서도 알고리즘이 Grip/Trigger로 독립 판단할 수 있어야 했기 때문이다.
3. **이론이나 방법:** 두 버튼이 모두 0.2 이하인 첫 행을 History에 넣은 뒤 판단한다. 놓기 시작~완료 사이 65%의 중심과 유효 운동의 최고 속력 중심 주변을 가중해, Controller 위치 차분 속도 벡터를 평균한다. 발사 pose는 최근 과거 Held pose, 각속도는 0이다. Evaluation의 추가 관찰 프레임은 0이며 History 보존 길이는 최소 약 0.45초로 확보한다.
4. **조건·제한 사항:** 소스의 Live 기본 추가 관찰 프레임 3은 변경하지 않았다. 알고리즘 설정값은 검증된 인체 운동 상수가 아니다. Held pose가 없거나 오래되면 실행을 중단하고 계산 실패는 Cancel로 처리한다. 기존 결과는 덮어쓰지 않는다. 당시 8개는 실제 Impact, 004·008은 10초 종료까지 실제 Impact가 없었다.

## 2026-10-25 — 004·008 바닥 충돌 미검출 원인 확인

1. **무엇을 수정했는가:** 독립 충돌 관찰과 구 이동 경로 검사를 추가해 원인을 진단하고, 미완료 Proposed도 점선으로 관찰할 수 있게 했다.
2. **왜 수정했는가:** 두 결과가 저장됐지만 Impact가 없어 완료 궤적 표시에서 빠졌기 때문이다.
3. **이론이나 방법:** 실제 Scene 재실행에서 두 공이 Floor 범위 안의 두께 없는 Plane을 통과했고, 독립 충돌 콜백도 없음을 확인했다. 같은 구간의 SphereCast는 바닥을 검출했다. Recorder가 받은 이벤트를 누락한 경우와 구분했다.
4. **조건·제한 사항:** 당시 Discrete 충돌 검출, 약 0.02초 물리 간격, 중력·Collider를 바꾸지 않았다. PhysX 내부 원인까지 확정한 것은 아니다. 두께 있는 바닥은 팀원 A와 합의한 뒤 TestMode와 Evaluation에 동일 반영할 후속 작업으로 남았다. 이후 추정 Impact는 별도 항목에 기록한다.

## 2026-10-25 — Game View 입력 UI와 자유 카메라

1. **무엇을 수정했는가:** Game View에서 경로 입력→로딩→필요 시 알고리즘 실행·저장까지 연결했다. 잠시 표시됐다 사라지는 알림, Reference 스위치, 경로 지우기 X, 범례를 추가했다. 고정 시점 버튼은 제거하고 자유 카메라를 적용했다.
2. **왜 수정했는가:** Inspector 의존을 줄이고 시뮬레이션 공간을 가리지 않으면서 데이터를 조작·관찰하기 위해서다.
3. **이론이나 방법:** 우클릭 드래그로 회전하고 우클릭+WASD로 이동한다. Q/E는 하강·상승, Shift는 빠른 이동, Esc는 조작 해제다. 입력 중 카메라 조작을 막고 데이터 변경 후에도 수동 시점을 유지한다. 계산 중에는 중복 실행을 차단한다.
4. **조건·제한 사항:** 기존 Proposed가 있으면 재계산하지 않고 읽는다. 손상 결과도 자동 덮어쓰지 않는다. 알림은 번호 없이 색으로 구분한다. 실제 기기 입력 감각과 화면 픽셀 검증은 자동 검사와 구분한다.

## 2026-10-25 — Impact 평면 원형 테두리와 X 표시

1. **무엇을 수정했는가:** Impact 반 구를 공 지름에 맞는 평면 원형 테두리+X로 교체했다. 최종 원과 X는 궤적의 초록색·주황색·보라색을 사용하고 Release 구만 어두운 색을 유지했다.
2. **왜 수정했는가:** 착지점을 입체 공과 혼동하지 않고 명확하게 보기 위해서다.
3. **이론이나 방법:** 표시 전용 Mesh를 바닥 평면에 두고 겹침 방지를 위해 약간 띄운다. 실제 접촉 좌표와 공의 물리 크기는 바꾸지 않는다.
4. **조건·제한 사항:** 마커에는 물리 충돌체를 추가하지 않는다. 표시를 위한 평면 투영과 평가에 쓰는 접촉 좌표를 구분한다.

## 2026-10-25 — 작업 3-A: Reference CSV 로딩과 정적 표시

1. **무엇을 수정했는가:** Reference CSV 경로 입력·검증·해시 대응·보라색 세 번째 궤적을 연결했다. Reference는 Replay와 독립적으로 ON/OFF만 표시를 바꾸도록 했다.
3. **이론이나 방법:** 기존 Ball 23열 계약, Held 없음, 첫 Release부터 마지막 Impact까지 단일 비행을 확인한다. 실제 파일 SHA-256을 Attempt metadata와 비교한다. 경로 변경·X·오류는 이전 Reference를 무효화한다.
4. **조건·제한 사항:** Reference는 가능한 overhand 초기 상태로 발사해 만든 목표 궤적이며, 임의 참가자 투척 기록으로 단정하지 않는다. 파일은 접근 가능한 임의 위치에 둘 수 있다. metadata에 있는 다른 PC의 경로는 사용하지 않는다. 해시 일치는 동일 파일의 근거이며 좌표계 동일성의 증명은 아니다.

## 2026-10-25 — 작업 3-B: 개별 궤적 오차와 착지 오차

1. **무엇을 수정했는가:** Reference 대비 Baseline/Proposed의 궤적 RMSE, 착지 오차, 비행 시간·비교 구간을 계산했다. Reference나 Attempt 변경 시 점수를 갱신·무효화하도록 했다.
3. **이론이나 방법:** 각 Release를 경과시간 0으로 맞추고 완료된 세 비행의 가장 짧은 공통 시간까지 0.020초 간격으로 위치를 선형 보간한다. 궤적 오차는 `sqrt(Σ(dx²+dy²+dz²)/K)`, 착지 오차는 `sqrt(dx²+dz²)`다. 위치는 공 중심, 착지는 접촉점을 사용하며 단위는 m다.
4. **조건·제한 사항:** 최소 3표본, 외삽 없음, 격자에 맞지 않는 마지막 잔여 시간 제외. Release→Regrab은 제외하고 여러 완료 비행을 임의 선택하지 않는다. 세계 좌표를 직접 비교하며 발사 위치 차이도 포함한다. 상대 위치 정렬·시간 길이 정규화·목표 보정은 없다. 당시 미완료 004·008은 제외됐으나 이후 추정 Impact 적용으로 변경됐다.

## 2026-10-25~26 — 오른쪽 평가 패널과 상세 접기

1. **무엇을 수정했는가:** 평가를 오른쪽 범례 아래 반투명 패널로 옮기고 폭을 줄였다. 핵심 세 지표와 펼쳐 보는 평가 상세를 분리했다.
2. **왜 수정했는가:** 긴 평가 설명이 시뮬레이션과 궤적을 가리는 문제를 줄이기 위해서다.
3. **이론이나 방법:** 표에는 결과를, 상세에는 비교 구간·표본 수·비행 시간·제외 사유·좌표계 제한을 표시한다. 두 조건의 유효 Attempt 집합이 같고 표시값이 다를 때 작은 값만 강조한다.
4. **조건·제한 사항:** N/A·표시값 동률·서로 다른 유효 집합에는 우열 강조를 하지 않는다. 강조는 수치 비교이며 통계적 유의성 판단이 아니다. 상세 열기·닫기는 계산이나 Replay를 재실행하지 않는다.

## 2026-10-26 — 묶음 입력·Attempt 선택·전체 궤적과 Replay

1. **무엇을 수정했는가:** 단일 Attempt 외에 상위 묶음 폴더 입력을 지원하고, 전체 궤적 보기·Attempt 드롭다운·전체 Replay를 추가했다. UI는 Reference→CSV Load→Show All Trajectories→Replay 순서다.
2. **왜 수정했는가:** 같은 목표에 대한 여러 투척을 한 단위로 준비하고 관찰·평가하기 위해서다.
3. **이론이나 방법:** 바로 아래 Attempt 폴더를 순서대로 처리한다. 묶음 결과는 `<묶음명>_Proposed CSV`에 준비하며 유효한 기존 결과는 재사용한다. 전체 Replay는 각 비행 Release를 0초에 맞춰 기록 위치만 표시하고 Reference는 정적으로 유지한다.
4. **조건·제한 사항:** ZIP·재귀 탐색은 지원하지 않는다. 현재 Controller/Ball/metadata가 필요하며 잘못된 항목을 보고한 뒤 다음 항목을 계속 처리한다. 단일 입력 저장 경로는 `ProposedTelemetry`다. 여러 물리 시뮬레이션을 병렬 실행하지 않으며 Replay 중 알고리즘·Recorder를 다시 실행하지 않는다.

## 2026-10-26 — 묶음 Precision과 범례 강조

1. **무엇을 수정했는가:** Baseline/Proposed 묶음별 착지 산포를 계산했다. 전체 보기에서 범례에 마우스를 올리면 다른 종류의 궤적·마커·재생 공과 범례가 서서히 투명해지게 했다. 시도했던 선 굵기·테두리·전용 셰이더 변경은 취소했다.
2. **왜 수정했는가:** 반복 결과의 모임 정도를 확인하고 여러 선이 겹쳐도 종류별로 구분하기 위해서다.
3. **이론이나 방법:** 각 조건의 평균 착지점 `(평균 x, 평균 z)`에 대해 `sqrt(Σ[(x−평균 x)²+(z−평균 z)²]/N)`을 계산한다. 범례 강조는 약 0.3초 전환으로 비선택 종류의 불투명도를 10%까지 낮추고 벗어나면 복원한다.
4. **조건·제한 사항:** Precision 분모는 N이고 최소 2개가 필요하다. Reference까지의 거리와 다른 지표이며 개별 선택에서도 현재 묶음의 통계다. 동일 Reference 해시만으로 반복 실험 조건이 통제됐다고 증명하지 않는다. 선 스타일은 기존 설정을 유지하며 강조는 데이터·평가·물리에 영향을 주지 않는다.

## 2026-10-26 — 전체 보기 평균 오차

1. **무엇을 수정했는가:** 전체 보기의 궤적 오차와 착지 오차를 유효 Attempt별 점수의 산술평균으로 표시했다.
3. **이론이나 방법:** `평균 RMSE=Σ(각 Attempt RMSE)/유효 개수`, `평균 착지 오차=Σ(각 Attempt 착지 오차)/유효 개수`다. 각 투척에 같은 가중치를 부여하며 모든 위치 표본을 합친 RMSE가 아니다.
4. **조건·제한 사항:** N/A는 0으로 대체하지 않고 제외한다. 유효 개수·제외·비교 구간은 상세에 둔다. Attempt별 구간 길이는 다를 수 있다. 개별 선택은 개별 점수이며 Precision은 다시 평균하지 않는다.

## 2026-10-26~27 — 영어 지표명과 004·008 추정 Impact

1. **무엇을 수정했는가:** 지표명을 `Mean Trajectory RMSE`, `Mean Impact Error`, `Precision (RMS Radius)`로 바꾸고 개별 보기에서는 앞의 두 지표에서 Mean만 제거했다. 004·008의 바닥 접촉을 추정해 일반 실선·Impact 마커·Replay·세 평가와 평균에 포함했다.
2. **왜 수정했는가:** 바닥 통과로 누락된 두 결과도 평가하려는 사용자 결정에 따른 변경이다. 최초에는 추정 적용을 보류했으나 후속 요청으로 적용했다.
3. **이론이나 방법:** 실제 구 반지름·중심 오프셋·평면 Floor를 사용한다. 법선 n, 평면 위 점 o, 구 중심 c, 반지름 r에 대해 `d=dot(n,c−o)−r`로 두고, 첫 하강 접촉 구간의 `u=d_a/(d_a−d_b)`로 시각·위치를 보간한다. 유한 Collider 위인지 확인하고 접촉 이후의 지하 기록은 평가용 비행에서 제외한다.
4. **조건·제한 사항:** 원본 CSV는 수정하지 않고 메모리 결과만 보완한다. 실제 Recorder 충돌 여부는 보존한다. 기존 실제 Impact가 있으면 우선 사용하며 Regrab·범위 밖·접촉 구간 없음·비평면 바닥을 임의 보완하지 않는다. 추정 경고는 평가 상세에만 두고 별도 색·토글·분리 점수는 없다. 실제 충돌 대비 추정 정확도와 최소 오차는 보장하지 않는다.

## 2026-10-27 — 평가 하단 안내 제거

1. **무엇을 수정했는가:** 평가 패널의 ‘오차·분산은 작을수록 좋음’ 문구만 제거했다.
3. **이론이나 방법:** 해당 문구의 출력 호출과 전용 글자 스타일만 제거했다.
4. **조건·제한 사항:** 계산·지표·기존 배치는 변경하지 않았다.

## 2026-11-01 — 개발 문서 통합

1. **무엇을 수정했는가:** 분산된 작업 보고서·GPT 동기화 문서 13개를 이 문서로 통합하고 이전 파일을 제거했다. Evaluation README는 현재 사용 안내만 남겼다. 기존 보고서를 다시 만드는 자동 검사 출력은 Logs로 옮겼다.
2. **왜 수정했는가:** 과거 상태와 최신 갱신이 중복되어 현재 기능을 잘못 해석할 가능성이 있었기 때문이다.
3. **이론이나 방법:** 변경·이유·방법·제한의 짧은 템플릿으로 시간순 정리했다. 별도 이유가 없는 항목은 이유를 생략했다. 아키텍처 기준과 사용 안내는 변경 이력과 역할을 구분했다.
4. **조건·제한 사항:** 영문 설명의 중복본과 상세 로그는 재수록하지 않았다. 삭제한 추적 문서는 이전 Git 커밋에서 확인할 수 있다. 문서 통합 때문에 알고리즘·Scene·CSV 계약을 바꾸지 않는다. 이번 정리 후 Runtime/Editor 컴파일과 링크·삭제 문서 참조를 다시 점검했으며, 기존 Play Mode 검사를 새로 실행한 것은 아니다.

## 2026-11-02 — Controller CSV만으로 Proposed 실행

- Proposed의 Held Ball 위치·회전을 Controller world pose로 재현하도록 변경했다. Adapter의 과거 Ball Pose 조회, 두 CSV의 Held 상태 대조, 40ms 제한과 관련 Inspector 설정·통계·알림·로그를 제거했다. 결과 Playback은 History를 다시 공급하지 않고 저장된 궤적만 재생한다.
- 현재 Live에서 확인된 identity attach 관계를 재현해 Baseline이 먼저 놓은 뒤에도 알고리즘에 Controller 샘플을 계속 공급한다. 최초 `xri_select=1`에서 시작하고 이후 0인 행도 순서대로 전달한다. 기록값이나 미래 데이터를 보정·참조하지 않는다.
- Baseline Ball CSV는 표시·비교용 선택 입력이다. 없거나 형식이 잘못돼도 Controller→기존 알고리즘→기존 Rigidbody→Proposed CSV 생성은 가능하다. 기존 C, IThrowAlgorithm/ThrowDecision/ThrowState, TestMode/Live 코드, 물리 설정과 CSV header는 유지했다. C′는 적용하지 않았다.
- Runtime/Editor 컴파일 및 복제 Unity Play Mode에서 기존 10개와 추가 2개 입력을 검사했다. Ball CSV의 유무에 따른 발사 상태·전체 물리 궤적 동일, 잘못된 Baseline 격리, 다른 기존 알고리즘 교체, Cancel 시 미저장, 개별·전체 재생/카메라/Reference/Hover와 원본 해시 보존을 확인했다. 기존 정상 경로의 Proposed는 발견되지 않았고 신규 12개를 정상 경로에 복사했다. 기존 바닥 문제와 추정 Impact 처리는 유지했다. 재생성 12개 중 실제 Impact 미기록은 3개다. Unity 시작 시 기존 SearchDatabase 인덱싱 예외가 별도로 기록됐지만 기능 검사 종료 코드는 0이었다. 실제 기기·사용자 조작·화면 픽셀·Player 빌드는 검증하지 않았다.

## 2026-11-02 — 최종 Algorithm C(C′) 연결과 공통 알고리즘 실행부 정리

- main `e927494`의 릴리즈·속도 모델을 원본대로 도입하고 기존 `ProposedCThrowAlgorithm`의 내부를 C′ 연결 구현으로 교체했다. 파일명/GUID를 유지해 참조를 보존하며 구버전 C의 두 버튼·고정 대기 실행 코드는 제거했다. C와 C′를 별도 알고리즘 선택지로 남기지 않았다.
- 두 모델을 기존 IThrowAlgorithm에 연결해 분리 결정과 ThrowState를 반환한다. 공통 평가 매니저의 C 클래스 확인·추가 프레임 제한·임계값 진단을 제거했고, 취소 사유는 선택적인 공통 IThrowAlgorithmDiagnostics로 받는다. Controller-only History, 기존 ThrowBall/Telemetry/CSV 계약을 유지했다.
- Runtime/Editor 컴파일과 복제 Unity Play Mode에서 검증했다. 실제 12개 입력의 C′ 모델 직접 실행과 인터페이스 실행 결과가 일치했고, Ball CSV 유무/잘못된 Baseline 격리, Trigger 독립성, 합성 Live 초기 History/Replay 대응, 다른 알고리즘 교체, Cancel 시 미저장, 개별·전체 보기/재생/카메라/Reference/Hover를 확인했다. 기존 10개와 추가 60개 묶음 모두 성공해 C′ CSV 70개를 반영하고 이전 C CSV 70개는 ProposedArchive에 해시 검증 후 보관했다.
- 원본 Controller/Ball, TestMode/ThrowController/ThrowBall/Recorder 및 물리 설정은 유지했다. 실제 Floor Impact 미기록과 기존 평가용 추정 처리는 그대로다. 실제 XR 입력·운동값 공급과 Live 분리 타이밍, 최종 화면 픽셀/Player 빌드는 미검증이다. Unity 시작 시 별도의 기존 SearchDatabase 예외가 기록됐지만 기능 검사 종료 코드는 0이었다. 알고리즘/설정을 바꾸면 기존 저장 결과를 보관한 뒤 재생성해야 하며 알고리즘별 저장 폴더 분리는 이번 범위에 포함하지 않았다.

## 2026-11-02 — main 통합 충돌 해결 및 기존 프레임워크 복구

- 별도 통합 브랜치에서 main `e927494`를 병합하고 `ProposedCThrowAlgorithm.cs` 충돌은 검증된 `1e38ce9` 구현으로 해결했다. main에서 자동 반영된 ThrowController/ThrowBall/ThrowInputSource/ThrowMotionHistory/ThrowTrialManager와 TestMode 연결도 기존 검증 구성으로 명시적으로 복구했다. 새 2x2 제어 구조의 전용 Editor·선택 유지 Reader·XRI 모델 및 meta는 제거했다.
- 충돌 파일만 선택하면 main의 새 프레임워크가 남기 때문에 전체 병합 결과를 맞췄다. C′ 원본 계산, 공통 IThrowAlgorithm과 Controller-only Evaluation은 유지했다. 팀원 A의 미병합 최신 작업을 새로 반영하거나 Threshold를 변경한 작업은 아니다.
- 통합 후 Runtime/Editor 컴파일과 복제 Unity Play Mode를 검사했다. 두 Scene의 기존 알고리즘 슬롯·Grab Policy·Recorder·C′ 참조 및 누락 스크립트 없음, Ball/Floor/Cube 물리 일치를 확인했다. 실제 12개 상세 대조와 10+60개 묶음 실행, 기존 UI/재생/평가 검사를 통과했다. 원본 입력과 정상 경로의 Proposed 70개 해시를 보존했다.
- 원래 PR 브랜치에 통합 결과를 반영하되 main 자체를 병합하는 단계는 별도다. TestMode는 로컬 검증 버전으로 복구했으며 팀원 A의 최종 최신화는 후속 병합으로 관리한다. 실제 XR 기기·화면 픽셀 검증은 포함하지 않았다. 시작 시 기존 Unity SearchDatabase 예외가 별도로 기록됐지만 기능 검사 종료 코드는 0이었다.

## 2026-11-03 — 알고리즘 B 골격 및 Baseline State 분석

- C′ 전용 계산·연결·검사 코드를 제거하고 B를 두 Scene에 연결했다. B는 기존 Baseline PoR 판단을 공유하고 State 생성 슬롯은 비워 두었다. Live 미보정 B는 XRI Native를 사용한다. 기존 설정 항목으로 Grip 단독 Grab/Release/Re-arm을 맞췄다.
- B 계산 방향을 정하기 전에 관찰할 수 있도록 Evaluation CSV Load를 Baseline 분석 모드로 연결했다. 기존 C′ 결과는 B로 재사용하지 않으며 원본 CSV와 기존 결과 파일을 보존한다.
- State Analysis에서 Attempt/flight segment별 Release 기록 State·착지 거리/좌우/앞뒤 오차, Controller 속력/방향의 시간 그래프, 축 선택 산점도를 제공한다. 관찰 구간 조절은 화면 표시용이다. 알고리즘 window·가중치·보정 수식은 구현하지 않았다.
- 착지 기준은 대응한 Reference의 Impact이며 방향 기준은 Reference 발사→착지의 수평 방향이다. Release는 Live Recorder의 기록 행을 관찰하므로 정확한 물리 분리 순간과 동일하다고 보장하지 않는다. 실제·추정 Impact에 대한 추가 분리 기능은 만들지 않았다. Runtime/Editor 컴파일과 복제 Unity 6000.3.24f1 Play Mode 검사에 통과했다. 실제 10개 Attempt의 분석값, 빈 State의 XRI 위임, C′ 결과 미재사용, CSV 해시 보존, 개별/묶음 Replay 진입 및 두 Scene의 물리 일치를 확인했다. 로그는 `Logs/BAnalysis-Fixture.log`다. 기존 Unity SearchDatabase 시작 예외는 별도로 발생했다. 실제 XR 투척·마우스 조작·화면 픽셀·Player 빌드는 미검증이다.

## 2026-11-05 — 새 Attempt 묶음 및 동적 Reference 연결

- `memberA_throw_sixty2`의 `attempt_000~059`, `<session>_attempt_NNN` CSV와 layoutVersion 2 metadata를 지원했다. 기존 이름 규칙도 유지하고 새 형식의 trialId/sessionId/attempt 대응을 검증한다. Controller 42열·Ball 23열은 변경하지 않았다.
- 새 Live 저장 구조에서는 폴더명이 CSV ID와 같지 않고 Attempt가 0부터 시작하므로 기존 로더가 거부했다. iteration은 별도 반복 번호로 보존한다.
- metadata에 기록된 Reference 파일명을 PC의 알려진 로컬 경로에서 찾고 SHA-256이 일치할 때 자동 연결한다. Live에서 생성된 동적 Reference를 그대로 사용하며 위치·속도를 재보정하지 않는다. 원본 Attempt 및 Reference 파일은 읽기 전용으로 취급한다.
- 자동 탐색이 실패하면 Reference 입력란에서 직접 연결한다. 실제 데이터 60개는 하나의 세션·동일한 동적 Reference 해시를 기록하고 있다. Runtime/Editor 컴파일, 복제 Unity Play Mode에서 새 형식 60개 및 기존 형식 10개를 통과했다. 동적 Reference 자동 연결·해시 대응, ID 불일치 거부, 분석 수치·재생 진입 및 원본/기존 결과 CSV 해시 보존을 확인했다. 로그는 `Logs/LayoutV2-Native.log`, `Logs/LayoutLegacy-Native.log`다. 기존 Unity SearchDatabase 시작 예외는 별도로 기록되었다. 실제 XR 개인화 Reference 생성 과정 및 화면 조작은 이번 검사 범위가 아니다.

## 2026-11-09 — History 시점·구간 실험 화면 v2

- 기존 분석 화면을 공통 레이아웃의 네 탭(시점/구간/묶음/State 분포), 이름만 있는 Attempt 목록·↑↓ 선택, 오른쪽 선택/전체 3D 미리보기로 구성했다. 실제 Release는 고정하고 전체 잡기 History에서 과거 시점·구간을 선택한다.
- History 선택 규칙을 시험하도록 동일한 상대 시간 설정을 전체 Attempt에 적용하고 결과는 메모리에만 보관한다. 별도 PhysicsScene에 기존 Ball·환경을 같은 설정으로 복제하고 ThrowBall Override와 기존 Impact 처리를 재사용한다. Live 프레임워크·Scene·CSV 계약은 이번 작업에서 수정하지 않았다.
- 시점 후보는 과거 Controller pose와 계산 속도, 구간 후보는 선택한 기준 pose와 시간/사용자 가중 속도 벡터 평균을 쓴다. 각속도는 0, attach는 기존 identity 관계다. 기록된 Baseline 분석표는 후보 결과와 분리하며 B의 실제 State 생성 슬롯은 비어 있다. 묶음 비교의 실제 6개 시간 후보로 개선/악화를 확인한다.
- Runtime/Editor 컴파일, 복제 Unity Play Mode에서 실제 60개 시점·균등/가중 구간 계산, 360개 비교 셀, State/시간 대응·선택·캐시 재열기·CSV 해시 보존 검사를 통과했다. 실제 Release 시점 Controller State 시험의 59개는 Impact 오차를 얻었고 나머지는 N/A로 유지했다. 기존 SearchDatabase 시작 예외는 별도로 발생했다. 그래픽 실행 로그에 새 UI 예외는 없었지만 앱 접근 승인 시간 초과로 화면 캡처·물리 마우스 조작은 확인하지 못했다. 검증용 클래스·파일은 사용 후 제거했다.

## 2026-11-09 — History 실험의 변수 통제와 분석 화면 정리

- 묶음 비교의 고정 시간 후보 표를 제거하고 시점/구간/State 분포 세 탭으로 정리했다. 구간 옆에는 현재 설정의 Attempt별 착지 오차 변화 한 열만 표시하며 목록 선택·스크롤을 대응시켰다. State 분포의 History는 제거했다.
- 두 실험 탭에서 발사 위치를 과거 선택 위치 또는 기록된 실제 Release 위치로 선택한다. 과거 구간 위치는 끝 샘플을 사용하고 회전은 선택 샘플을 유지한다. 속력·상하각·수평 방향은 각각 해당 Attempt의 Baseline 발사 값으로 고정할 수 있다. 기록 그래프는 그대로 두고 후보 State 성분만 통제한다.
- 구간은 시작/중간/끝 pose 및 균등/가중 모드를 제거하고 사용자 가중치만 남겼다. 네 노드의 선형 가중치와 Δt로 속도 벡터를 평균하며, 모두 1이면 균등 평균이다. 그래프 양끝은 선택한 시작/끝 ms다. 신호명은 작은 글씨로 오른쪽에 옮겼고 3D 미리보기는 기존 카메라 Navigate를 재사용해 우클릭/WASD/QE/Shift/Esc로 조작한다.
- Runtime/Editor 컴파일과 복제 Unity Play Mode에서 실제 60개 Attempt의 위치 선택 두 방식·고정 8개 조합·균등/사용자 가중 구간·과거 표본 사용·선택 및 캐시 재열기를 확인했다. 모든 persistent CSV 해시와 파일 개수 보존, 빈 B State 슬롯 유지, 카메라 이동 API를 확인했다. 기존 SearchDatabase 시작 예외는 별도 발생했다. 실제 마우스 조작·최종 화면 배치는 미검증이다. 검증용 클래스·임시 컴파일 결과·검사 로그는 사용 후 제거했다. Live/TestMode·물리 설정·알고리즘 계약은 이번 변경 대상이 아니다.

## 2026-11-10 — B 구현 전 History 선택 실험과 별도 세션 검증

- 실제 Release 시각을 0ms로 유지하고 기본 후보는 Baseline 기록 그대로 표시하도록 분석창을 맞췄다. 과거 시점에서 선택 성분만 교체하며 기본 위치·회전·각속도는 Release 기록을 유지한다. 정확한 시점 재현을 위해 ms 입력·적용을 추가했다. Release 입력 판단과 B State Generator는 변경하지 않았다.
- 60회씩 세 세션에서 Unity Rigidbody 13,080회 시뮬레이션을 수행했다. 탐색의 7개 성분 조합×20개 시점, 시간 세분화·구간 폭·가중·위치·속력 최고점 실험 후 -110ms 상하각 교체를 고정하고 별도 두 세션에 적용했다. 탐색/별도1/최종검증 평균 착지 오차는 Baseline 0.907/3.467/1.584m, 후보 0.768/2.883/3.024m였다. 마지막 세션에서 실패해 일반 규칙으로 채택하지 않았다. 구간 평균·가중은 추가 이점이 작거나 같은 검증 실패를 보였다.
- 과거 각도 분포가 세션마다 달랐고 최종 세션에서는 -82.5~80.1도로 넓었다. 같은 시간 지연이 같은 운동 상태를 보장하지 않는다는 관찰이다. 새 패턴을 억지로 추가하거나 검증 결과에 맞춰 재튜닝하지 않았다. 기록 State 재발사의 착지점 차이가 일부 후속 Attempt에서 1m 이상 발생해 시뮬레이션 재현 한계를 명시했다. 공식 평가에는 모든 Attempt·기존 Impact 추정을 포함했다.
- Runtime/Editor 컴파일·Play Mode·Framework 연결 검사를 통과했다. 원본 CSV/metadata 561개 해시 보존, 미래 샘플 미사용, 독립 XZ 거리 계산(0.00002m 이내), 실제 Game View 캡처 10장을 확인했다. 기존 Unity SearchDatabase 시작 예외는 별도 발생했다. 실제 수동 마우스 조작·XR·Player 빌드는 미검증이다. 임시 Unity 실험/캡처 클래스와 로그는 사용 후 제거했다.
- 결과·조건·반례·신뢰구간의 한계·사용자 재현 시나리오는 [연구 보고서](Research/PoR_20261110/REPORT.html)에, 전체 수치는 같은 폴더의 JSONL/요약 CSV에 보존했다. B 알고리즘은 구현하지 않고 후보 검증 결과까지만 남겼다.

## 2026-11-10 — 움직임 특징에 따른 History 시점 선택 후속 연구

- 탐색 `2026-11-04_23-56-45`와 검증 두 세션에서 최고 속력 전후·속력 상승 단계·상하각 변화율·수직 속도 최고점의 14개 규칙과 7개 성분 조합을 비교했다. Attempt별 실제 과거 샘플, 앞뒤 한 샘플·200ms 범위 민감도까지 24,900개 조건 기록, 중복 계산을 제외한 Unity Rigidbody 15,440회 시뮬레이션을 수행했다. 실제 Release 판단·시각은 유지했다.
- 탐색의 대표 규칙은 최고 속력 70% 이상인 샘플 중 수직 속도 최대 시점의 상하각만 사용하는 조건이었다. 평균 착지 오차는 탐색/검증1/검증2에서 Baseline 0.907/3.467/1.584m → 0.773/2.927/1.919m였다. 최고점을 기준으로 정렬해도 개별 최소 오차 시점의 분산이 줄지 않았고, 상하각에 다른 성분을 결합한 추가 이점도 확인하지 못했다.
- 사전 계획한 민감도 중 대표 시점의 다음 Controller 샘플을 쓰면 평균 0.853/3.060/1.507m, 전체 180회 1.986→1.806m로 개선됐다. 한 샘플에 따른 큰 변동과 개별 악화 반례가 있어 후속 후보로 보관했다. 이미 본 검증 자료의 재사용과 다중 탐색 한계를 명시했고 결과에 맞춘 추가 임계값·예외 조건은 만들지 않았다. B State 생성은 구현하지 않았다.
- Runtime/Editor 컴파일·Play Mode·기존 프레임워크/물리 대응, 독립 시점 선택·속도 재구성·XZ 거리, 실제 Game View 캡처 11개와 수치 대응을 확인했다. 원본 CSV/metadata 561개 해시와 프로젝트 C#/Scene을 보존했다. 일부 조합의 History 부족·Impact 없음은 N/A와 유효 n으로 기록했으며 임의 값을 만들지 않았다. 기존 Impact 추정과 재발사 오차 한계는 유지했다. 실제 XR·수동 조작·Player 빌드는 미검증이다.
- [후속 연구 보고서](Research/PoR_Features_20261110/REPORT.html)에 가설·절차·평균·반례·캡처·직접 재현 시나리오를 정리했다. 같은 폴더에 전체 조건·선정 시각·관찰 기록표와 재계산 Python을 보존했다. 임시 Unity 실험·캡처 클래스와 로그는 사용 후 제거했다.

## 현재 적용 상태와 검증 한계

- **현재 알고리즘:** 기본 Proposed는 B다. PoR은 Baseline과 같고 State 생성은 비어 있다. Evaluation은 Baseline 분석을 수행하며 B 결과를 생성하지 않는다.
- **프레임워크:** Offline은 동일 입력의 서로 다른 처리 결과를 비교하는 개발·튜닝 환경이다. Live는 참가자가 두 조건을 실제 경험하며 수행하는 별도 사용자 평가다. Offline 결과만으로 Live 효과를 결론내리지 않는다.
- **기록 계약:** Controller 42열, Ball 23열을 유지한다. 실제 Ball 상태 이름은 `is_held`, `release_event`, `impact_event`다. 기존 샘플의 `xri_select`가 모두 0인 문제를 가짜 값으로 보정하지 않았다.
- **파일 위치:** Capture 입력 묶음은 `Application.persistentDataPath/ThrowTelemetry`, 묶음 Proposed는 `<묶음명>_Proposed CSV`, 단일 Proposed는 `ProposedTelemetry`다. 현재 PC의 기본 루트는 `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw`다. 저장소의 Assets 샘플은 자동 Capture 출력과 별개다.
- **환경:** Evaluation은 TestMode 기반의 별도 Scene이다. 2026-11-20부터 협탁·두꺼운 바닥·과제 타겟은 Evaluation 전용 배치로 관리한다. Scene Builder는 전체 Evaluation Scene을 다시 생성하므로 환경만 안전하게 갱신하는 도구로 취급하지 않는다.
- **이전 Ball Pose 공급 방식의 10개 묶음 수치(재생성 전):** 추정 포함 평균 RMSE는 Baseline 0.916136m / Proposed 1.034421m, 평균 착지 오차는 1.366497m / 2.118229m, Precision은 1.224901m / 0.926426m다. 모두 유효 개수 10개이며 알고리즘 우수성을 입증한 결론은 아니다.
- **확인한 검증:** Runtime/Editor 컴파일, 복제 Unity 6000.3.24f1 Scene/Play Mode, 실제 10개 입력·결과, 합성 계산·실패 조건, 원본 해시 보존, 기존 파일 비덮어쓰기, 전체/개별 재생·Reference·Hover·카메라 연결을 검사했다. 독립 계산과 최신 평균·Precision은 0.00001m 이내로 일치했다.
- **남은 한계:** 현재 확인한 identity attach 설정 이외의 Held pose 재현, 실행 간 월드 원점·방향 동일성, 통제된 반복 실험 조건, 추정점의 실제 충돌 대비 오차, 두꺼운 바닥 효과는 검증 완료가 아니다. 실제 사용자 입력 감각·최종 화면 픽셀·성능·XR 기기·Player 빌드도 별도 확인이 필요하다. 기존 Unity SearchDatabase 예외와 의도한 잘못된 입력 검사 로그를 기능 검사 결과와 구분한다.

## 핵심 코드 찾기

- 순차 실행·결정 적용·저장 조율: `Assets/ThrowResearch/Scripts/Evaluation/ThrowEvaluationManager.cs`
- Controller와 identity attach Held pose 공급: `Assets/ThrowResearch/Scripts/Evaluation/ControllerReplayAdapter.cs`
- Algorithm B 연결/빈 State 확장: `Assets/ThrowResearch/Scripts/Throw/ProposedBThrowAlgorithm.cs`, `ThrowStateGenerator.cs`
- State 분석 계산/화면: `Assets/ThrowResearch/Scripts/Evaluation/AttemptStateAnalysis.cs`, `AttemptAnalysisView.cs`
- Rigidbody 적용: `Assets/ThrowResearch/Scripts/Throw/ThrowBall.cs`
- 궤적·착지 오차와 평균: `Assets/ThrowResearch/Scripts/Evaluation/TrajectoryEvaluation.cs`
- 묶음 Precision: `Assets/ThrowResearch/Scripts/Evaluation/GroupPrecisionEvaluation.cs`
- 추정 Impact: `Assets/ThrowResearch/Scripts/Evaluation/BallTrajectoryData.cs`의 `EvaluationFloorImpact`
- UI·카메라·표시: `EvaluationGameView.cs`, `EvaluationFreeCamera.cs`, `BallTrajectoryVisualizer.cs`
- 묶음 처리: `EvaluationAttemptGroup.cs`


## 2026-11-17 — Attempt별 현실 손·공 기록으로 Ref 생성

- 정리된 Manifest의 참가자 폴더(P1 등)를 CSV Load로 읽어 손 기록·공 Release 한 행·Release JSON을 연결하고, Attempt별 보라색 Ref를 생성하도록 추가했다. 미대응 분리/삭제 코드는 없고 Capture 로더·CSV 헤더·Live 알고리즘 계약은 유지했다. 전체 궤적 보기 기능은 제거하고 드롭다운의 개별 선택은 유지했으며 Precision은 계산 중지/N/A로 바꿨다.
- Ref는 공의 전방·수직 위치·속도에 px/vx=0, 회전 identity, 각속도 0을 적용하고 기존 HistoryCandidateSimulation/ThrowBall/Unity Physics로 계산한다. 손·공 위치를 강제로 맞추지 않는다. JSON의 추정 Release 시각을 사용하며 마지막 72Hz 손 행을 Release 시각으로 대체하지 않는다. 실제 버튼 PoR 판단과 Baseline/Proposed 생성은 이번 단계에서 수행하지 않는다.
- 생성 CSV는 기존 Ball 23열로 ReferenceTelemetry/<참가자>/<UTC시각>_<고유값>에 저장하고 입력 해시·시간 근거·가정·Impact 출처를 JSON으로 남긴다. 관측된 현실 전체 궤적/착지가 아닌 발사 정보 기반 시뮬레이션이다. 미완료 Ref는 점선이고 가짜 Impact를 추가하지 않는다. 기존 평면 바닥 접촉 추정이 쓰이면 상세에 남긴다. 지하 꼬리는 기본 카메라 범위에서만 제외한다.
- 격리 복제 프로젝트의 Unity 6000.3.24f1 C# 컴파일·Play Mode에서 7명/380개 Ref 생성, 기존 Live 3묶음/180개 로딩·분석, 입력 파일 해시 보존, 개별 Ref 전환·ON/OFF·정적 표시, 알고리즘/Recorder 미실행, Precision 계산 중지를 확인했다. 275개는 Floor 종료 지점이 있고 105개는 Floor Impact 없는 미완료 결과다. 미완료 결과의 바닥 높이 통과 좌표는 기존 Plane 범위 밖(+Z 25m 초과)이었으며 Collider 크기·두께·갱신 간격은 바꾸지 않았다. 모든 정상 완료 CSV는 기존 Reference 로더로 다시 읽었다. XR 장치·최종 Game View 픽셀·Player 빌드는 미검증이며 Unity SearchDatabase 시작 오류와 OpenXR Runtime 부재 로그는 검사 결과와 구분한다. 임시 검증 클래스·복제 프로젝트는 검증 후 제거한다.

## 2026-11-20 — Evaluation 거리·타겟 과제 공간

- 기존 1m 높이의 상판과 공의 초기 위치를 유지하고, 빨간 큐브를 폭 2.1m·깊이 0.5m인 다리형 협탁으로 교체했다. 바닥은 64×80m로 확장하고 표면을 Y=0에 유지한 채 아래로 1m의 BoxCollider를 적용했다.
- 시작선 중앙 `(-1.5, 0, 0.3)`에서 월드 −Z 방향으로 5·10·15m 바닥 원과 벽 앞면을 배치했다. 벽 원 높이는 1.5m다. 팀원 A의 타겟 메시·소재·셰이더를 재사용하고, 벽 미리보기는 선택한 한 벽만 활성화한다. 기본값은 모든 벽 비활성이다.
- 별도 Unity 프로젝트에서 C# 컴파일, 바닥 높이·협탁 상판·공 초기 위치, 기존 바닥 범위 밖의 합성 낙하, 거리별 벽 전환과 물리 충돌, 기존 Baseline 표시를 확인했다. 타겟 표시용 원은 충돌을 일으키지 않는다.
- TestMode 적용, 벽 과제의 명중·미명중 기록, Task 진행 및 실제 VR 투척은 후속 작업이다. 기존 평면에 맞춘 물리 동일성 및 관통 재현 감사의 전제는 이 레벨에 적용되지 않는다. 현실 Ref 후보 선별과 재생성은 수행하지 않았다.

## 2026-11-20 — 표지판형 타겟과 현실 투척 Ref 선별

- 오른쪽 5·10·15m 벽을 불투명한 얇은 판과 중앙 기둥으로 바꿨다. 기존 원 중심과 판 앞면 거리를 유지했다. 표지판 전환·엇갈림 배치와 TestMode 적용은 후속 작업이다.
- 현실 기록 380개의 원본 대응과 손의 위치·속력·Release 부근 시각을 확인했다. Unity Play Mode에서 바닥·표지판 조건별 총 1,900회 발사해 첫 접촉을 검사했다. 왼쪽 바닥 10·15m와 오른쪽 표지판 5·10·15m의 Ref를 만들었고, 5m 바닥은 가장 가까운 실제 바닥 접촉도 9.45m로 유보했다. 저장된 Ref 5개는 기존 23열 Reference 로더로 다시 읽었다.
- 전체 검사표, 원본과 발사 매핑, 선정한 CSV는 [과제용 Ref](Research/TaskReferences/README.md)에 있다. 공의 측면 성분은 관측되지 않았으며 손 시각은 재구성값이다. 벽 접촉 좌표는 CSV에 보존한다. 현재 평가 HUD의 벽면 오차와 Live 과제 진행은 미연동이다.

## 2026-11-20 — 거리 조건을 완화해 과제용 Ref 6개 재선정

- 바닥 원을 9.5·12.5·16m에 배치해 근·중·원거리 과제를 확보했다. 오른쪽 표지판은 기존 위치를 사용했다. 발사 좌표 변환, Ball과 Collider 물리 설정은 기존과 같다.
- 현실 투척 380개를 두 경로로 총 760회 발사했다. 지정한 면의 타겟 안에 먼저 닿고 손 기록이 적합한 후보에서 서로 다른 참가자 6명의 Ref를 선정했다. [현행 Ref CSV와 검사표](Research/TaskReferences/README.md)는 기존 고정 거리 선별 자료와 함께 보존한다.

## 2026-11-23 — 유저 세션 결과용 Evaluation 화면

- `ThrowEvaluation`을 알고리즘별·Task별 Live 세션 결과를 읽는 화면으로 전환했다. A 시안의 두 줄 입력부와 요약표에 평균 접촉 오차·Precision·명중 수를 표시하며, Task 메뉴에서 거리를 가리키면 고정 Ref의 원본 기록을 확인할 수 있다.
- TestMode 기준의 공통 시작 위치에서 공을 집는 배치를 사용한다. 바닥 Task는 해당 바닥 원을, 벽 Task는 해당 거리의 벽과 조준 원을 표시한다. 벽돌은 시각용 메시이고 벽 접촉은 BoxCollider 하나에서 구한다. Ref의 좌우 표시 위치를 공통 시작선에 맞춘다.
- 결과는 Main의 layoutVersion 3과 Task 메타데이터를 읽는다. 과제에 대응하는 유효 접촉만 오차·Precision에 반영하며, 지정한 면에 닿지 않은 투척은 명중 수에 포함하지 않는다. Live 시나리오 연결과 기기 테스트는 후속 작업이다.

## 2026-11-23 — 원 연구 거리 조건별 바닥·벽 Ref 재선정

- 원 연구의 5·10·15m 조건에서 서로 다른 바닥·벽 Attempt를 하나씩 골랐다. `ThrowEvaluation`에서 두 타겟의 수평 거리를 9.483·15.054·20.776m로 맞추고, 타겟 원 중심을 각 Ref의 첫 접촉점에 맞췄다.
- 380건의 원본·변환 기록을 대조하고 기존 Unity Rigidbody로 바닥과 벽에서 각각 발사해 760건의 첫 접촉을 기록했다. 공의 측정된 발사 높이와 속도 성분을 유지하고, 손의 Release 부근 전방 이동을 선정에 참고했다. 최종 씬 Play Mode에서 여섯 Ref의 첫 접촉점과 과제 전환 시 카메라 고정을 확인했다.
- [선별된 Ref CSV와 380건 검사표](Research/TaskReferences/README.md)를 보존한다. TestMode와 Live 시나리오는 이번 범위에서 다루지 않았으며, 참가자의 실제 VR 투척 난이도는 확인하지 않았다.

## 2026-11-24 — A씬 실험 시나리오와 B씬 평가 연결

- A씬(`TestMode.unity`)에 B씬의 [공통 과제·Ref 카탈로그](Assets/ThrowResearch/ThrowData/EvaluationTaskReferences.json)를 연결했다. 바닥과 벽 각각 근·중·원거리 9.483·15.054·20.776m, 벽 원 중심 높이 1.848·2.052·2.484m를 사용한다. Ref는 해당 CSV를 원본 데이터 그대로 표시하고 블록별로 복사해 보존한다. 이 경로에서는 참가자 캘리브레이션에 따른 Ref 재생성을 생략한다. 기존 동적 Ref 경로도 새 바닥의 BoxCollider를 사용할 수 있다.
- A씬의 큐브 시각 형상을 1×1m 협탁으로 바꿨다. 상판 높이 1m와 기존 공 대기·복귀 좌표를 사용한다. 바닥은 상면 Y=0, 가로 64m·길이 80m·두께 1m다. 선택한 벽 과제에서 폭 6m·높이 4.4m·두께 0.18m인 벽 하나가 활성화된다. 바닥 원과 벽 원의 명중 반지름은 0.65m다. 첫 실제 접촉 Collider를 바탕으로 바닥·벽 앞면·기타를 기록한다. 공 Rigidbody와 투척 알고리즘 설정은 기존 A씬 설정을 사용한다.
- [고정 실험 설정](Assets/ThrowResearch/Scripts/Scenario/Defaults/study_scenario.json)은 첫 실행 시 `persistentDataPath/ThrowTelemetry/Config/study_scenario.json`에 설치된다. Windows Editor에서는 `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw/ThrowTelemetry/Config/study_scenario.json`을 편집한 뒤 새 세션을 시작한다. `participantId`에는 설문과 대조할 참가자 코드를, `algorithmOrder`에는 등록된 방식 ID를 순서대로 입력한다. `practiceTaskId`, `practiceRepetitions`, `assessmentRepetitions`는 모든 방식에 공통 적용한다. 동적 Ref용 `scenario.json`과 `gt_references.json`은 별도 기존 설정이다.
- 기본 순서는 `XriBaseline → Physical`이다. 방식마다 바닥 근거리 연습 20회와 본 과제 6개(바닥 3개·벽 3개)를 각각 5회씩 진행해 총 50회를 배정한다. VR 화면에는 방식 순번만 표시한다. 해당 방식의 마지막 과제 이후 진행을 멈추고, 설문·휴식 뒤 진행자가 PC에서 Enter 또는 HMD 오른쪽 컨트롤러의 보조 버튼(B)으로 재개한다. Editor의 `ThrowTrialManager` 컨텍스트 메뉴에서 `Resume Study After Survey`로도 재개할 수 있다. 구글 폼은 참가자가 방식별 페이지를 작성하고 마지막에 한 번 제출한다.
- 기존 Controller·Ball CSV 헤더와 layoutVersion 3을 사용한다. 본 평가와 연습을 구분하는 `phase`, 방식 순번 `conditionIndex`, 공통 과제 키 `taskId`를 메타데이터에 추가했다. B씬에는 `ThrowTelemetry/Trials/<세션>` 또는 해당 폴더의 `session.json`을 넣는다. B는 연습을 본 집계에서 제외하고 과제 ID·거리·Ref 해시를 대조한다. 지정 면을 놓친 결과와 구역 내 비행 타임아웃은 미명중으로 집계하며, 오차와 Precision에는 지정 면의 실제 접촉점만 사용한다. 구역 이탈 등 무효 시도는 별도 결과로 저장하고 반복 횟수에서 제외한다.
- Unity 6000.3.24f1의 격리 Play Mode에서 두 방식의 연습과 본 과제 6개씩을 실행했다. 합성 XRI 잡기·놓기와 실제 Rigidbody 충돌을 사용해 대표 바닥·벽 Ref 재발사, 공 복귀, 방식 전환 대기·재개, 구역 이탈 재시도, 타임아웃을 확인했다. 15건의 Controller·Ball CSV 쌍과 B 세션 로더의 본 평가 12건 집계를 대조했다. 이전 `fitTarget` 바닥·벽 Ref 생성도 확인했다. 실제 HMD·컨트롤러의 버튼 동작, 기기 빌드와 참가자의 20.776m 과제 난이도는 아직 검증하지 않았다.
