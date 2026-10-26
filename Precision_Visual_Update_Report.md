# 궤적 선·범례 Hover·묶음 Precision

후속 갱신: 전체 보기의 RMSE·착지 오차는 Attempt별 유효 점수의 동일 가중 산술평균으로 표시한다. Precision 계산은 바뀌지 않았다. 최신 평균 정의와 검증은 `Group_Error_Mean_Report.md` 참고.

## 궤적 표시

- 사용자 요청으로 선 굵기 축소·새 테두리/가장자리 셰이더·화면 최소 두께·둥근 끝/코너 변경을 모두 취소했다.
- 기존 lineWidth 그대로와 기존 URP Particles/Unlit 재질, 미완료의 Sprites/Default 점선 마스크를 복원했다. 새 ThrowTrajectoryLine 셰이더/Resources 재질과 전용 폴더도 제거했다.
- Hover를 위한 알파 블렌딩만 지원하며 CSV 좌표/시간·선의 경로·마커 크기는 바꾸지 않는다. 선 개선을 소개했던 과거 시안은 현재 구현이 아니다.

## 전체 보기의 범례 Hover

전체 궤적 표시 중 우측 위 Baseline/Proposed/Reference 각 행에 마우스를 올리면 약 0.3초 SmoothStep 전환으로 해당 종류는 원래 불투명도, 나머지는 불투명도 10%로 표시한다. 선뿐 아니라 표시용 Release/Impact/재생 공도 같은 종류로 처리한다. 실제 물리 Ball에는 적용하지 않는다. 범례의 색상 점·짧은 선·글자 및 글자 그림자도 같은 애니메이션 알파를 사용한다.

범례 밖으로 이동하면 약 0.3초 동안 서서히 원래 불투명도로 돌아온다. 빠르게 다른 행으로 옮기면 현재 알파부터 이어서 전환한다. 포커스 상실/카메라 조작 중 커서 잠금도 강조를 해제한다. 단일 보기 복귀·새 묶음 로드에서는 즉시 정상 상태를 복원한다. Reference OFF를 ON으로 바꾸지 않으며 데이터/평가/재생 시간에는 영향을 주지 않는다. 범례를 누르는 별도 버튼/툴팁은 추가하지 않았다.

## Precision 정의

대표값은 **실제 Impact들의 평균 착지점으로부터의 XZ 거리 RMS(반경)**다. 표준적인 Precision 개념은 반복 결과의 퍼짐을 다루며, 이 프로젝트에서는 모호한 Precision 숫자 대신 아래 대표값을 명시했다. [NIST의 Precision·산포 설명](https://www.nist.gov/pml/nist-technical-note-1297/nist-tn-1297-appendix-d1-terminology)

`μx=Σxi/N`, `μz=Σzi/N`

`RMS radius = sqrt(Σ[(xi−μx)²+(zi−μz)²]/N)` (m)

- 각 조건의 **자기 평균점**을 사용한다. Reference에서의 거리를 계산하는 Impact Error와 다르다.
- 분모는 N이다. N−1을 사용하는 표본 표준편차 추정이나 평균의 표준오차가 아니다.
- 낮을수록 선택된 결과가 모여 있다. Reference를 향한 정확도와 독립된 분산 지표다.
- Baseline 묶음과 Proposed 묶음을 각각 계산한다. 단일 Attempt 선택에서도 이 행은 현재 로딩된 전체 묶음의 값이며, 선택한 한 Attempt의 값이 아니다.
- 실제 impact_event 좌표만 사용한다. 기존 완료 비행 검증을 재사용하며 regrab 비행·미완료·잘못된 이벤트/좌표·다중 완료 비행의 임의 선택을 허용하지 않는다.
- 로드된 Reference 파일 SHA와 metadata referenceSha256의 대응을 Attempt마다 확인한다. 미확인·불일치 항목은 제외한다. Reference 미연결/경로 변경/오류 시 결과를 무효화하고, 올바른 파일을 다시 로드하면 복구한다. 표시 ON/OFF와 Hover는 재계산하지 않는다.
- 최소 유효 Impact 2개가 필요하다. 부족하면 N/A다. 제외 수·사유·유효 수는 평가 상세에 표시한다.
- 두 조건의 유효 Attempt 집합이 같을 때만 단순 수치 강조를 허용한다. 집합이 다르면 같은 N이어도 강조하지 않는다. 유의성 검정이나 성능 우수성 판정은 하지 않는다.
- **현재 묶음의 기술통계**다. 동일 Reference 해시만으로 참가자·환경·조건·원점 등이 통제된 반복 실험이라고 입증하지 않는다. 실행 간 좌표 기준이 다르면 그 차이가 산포에 섞일 수 있다. 결과에 맞춰 정렬·이상치 제거·알고리즘 보정을 수행하지 않는다.

## 실제 데이터 결과

제공된 Reference와 ThrowTelemetry의 10개 Attempt 및 기존 ProposedTelemetry 결과를 검증용 복제 프로젝트로 읽어 계산했다. 원본 위치를 Unity float로 읽은 뒤 통계는 double로 계산한다. 독립 Python 구현과 1e−9m 이내로 일치했다.

|조건|유효/전체|제외|XZ RMS 반경 (m)|평균 X|평균 Z|
|---|---:|---:|---:|---:|---:|
|Baseline|10/10|0|1.224900771|−1.520766246|−7.296266222|
|Proposed|8/10|2|0.821297662|−1.127640530|−6.428236604|

Proposed 제외는 004·008의 실제 Floor Impact 미검출이다. 가짜 Impact나 마지막 공 좌표로 대체하지 않았다. **유효 집합이 10개 대 8개로 다르므로 두 값에 우열 색상을 넣지 않는다.** 미완료가 선택적으로 빠져 산포가 작아 보일 수 있으므로 이 표에서 Algorithm C의 우수성을 결론내리지 않는다.

## 변경 파일

- 신규 GroupPrecisionEvaluation.cs 및 meta: 조건별 RMS 반경·평균점·표본 수·제외 사유·비교 가능 집합
- 신규 Editor/PrecisionEvaluationChecks.cs 및 meta: 알려진 산포·좌표 평행이동/Y 불변·0 산포·미완료·해시 불일치·최소 N·비정상 입력 검사
- BallTrajectoryVisualizer.cs: 원래 선 스타일 복원, 종류별 알파 전환과 재질 속성 블록
- EvaluationGameView.cs: 전체 보기의 범례 영역 판정, 묶음 Precision 값과 상세 수/사유 표시
- EvaluationAttemptGroup.cs: 각 Attempt의 Reference 해시 보존, 묶음/Reference 변경 때 Precision 갱신
- ThrowEvaluationManager.cs: Reference 변경 통지
- TrajectoryEvaluation.cs: 기존 완료 비행 검증을 같은 런타임 어셈블리에서 재사용하도록 접근 범위만 확장. 기존 계산식은 유지
- 기존 Editor/EvaluationAttemptGroupChecks.cs: 실제 Precision, Hover, 새 재질과 기존 묶음 동작 검사 확장

기존 미커밋 묶음 기능과 UI 폭/투명도 수정을 보존했다. Scene·TestMode·알고리즘·Replay 입력·Recorder·물리·기존 CSV 스키마는 변경하지 않았다.

## 검증

그래픽 활성 D3D11 Unity 복제 프로젝트에서 실제 10개 그룹의 준비/단일·전체 표시/전체 Replay/신규 결과 생성/원본 해시 보존 검사와 새 Precision·Hover 검사를 통과했다. 셰이더 자산 연결과 Unity ShaderUtil 오류 검사도 통과했다. 첫 실행의 MaterialPropertyBlock 초기화 시점 오류는 수정 후 재검증했다.

Runtime/Editor C# 컴파일 검사와 기존 Reference·개별 평가·Replay 회귀 검사 결과는 후속 검증 기록을 따른다. 로그는 `Temp/GroupEvaluationChecks/Precision-Visual-2.log`, 결과는 `Precision-Visual-Report.md`다. 임시 파일은 Unity가 정리할 수 있다. 기존 SearchDatabase 예외와 의도된 누락 metadata 검사 예외는 별개다.

**미검증:** 실제 마우스 Hover·Game View에서의 최종 선 두께/배경 대비와 가독성·렌더링 FPS/GPU 메모리 계측·XR·Player 빌드. 자동 영역 판정/알파/재질 검사 통과가 모든 카메라와 해상도에서의 시각적 품질을 보장하지는 않는다.

최종 확인: Runtime/Editor C# 컴파일 통과. `Precision-Visual-2.log`에서 Group Checks PASS, `Precision-Reference-Regression.log`에서 기존 Reference Checks PASS. 첫 그래픽 검사는 NVIDIA RTX 3050 Laptop GPU/D3D11로 실행했으며, 기존 Reference 회귀 검사는 nographics로 실행했다. GUI 안내문만 이후 문구를 정리했다. 임시 로그를 제외한 계산 정의·실제 결과는 이 문서에 보존한다.

후속 검증: Animated-Hover.log의 그래픽 활성 Group Checks PASS. 원래 선 재질/굵기/끝·코너 복원, Hover 즉시 점프 없음, 0.15초 중간값/0.3초 10% 도달/밖으로 이동 시 복원, 단일 보기 초기화, Precision 기존 수치 및 원본 파일 해시·전체 Replay 검사를 통과했다. 범례 색상 점/선/글자는 동일 애니메이션 알파를 참조한다. 실제 마우스 조작과 최종 가독성은 수동 미검증이다.
