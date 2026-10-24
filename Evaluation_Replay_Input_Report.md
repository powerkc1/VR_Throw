# Replay input validation

Synthetic checks: PASS (causality, state conflicts, missing/stale pose, reset, metadata/CSV errors).

| Attempt | Controller | Ball | Held applied | No past | Mismatch | Stale | Max used age ms | First usable Controller time |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 221 | 124 | 132 | 1 | 1 | 0 | 13.037 | 18.76212440266454 |
| 2 | 258 | 144 | 167 | 2 | 2 | 0 | 12.753 | 26.673241902664813 |
| 3 | 199 | 112 | 102 | 1 | 2 | 0 | 12.647 | 34.3760224026646 |
| 4 | 211 | 118 | 123 | 2 | 1 | 0 | 12.907 | 40.77566010266446 |
| 5 | 179 | 101 | 88 | 1 | 2 | 0 | 12.500 | 47.4756678026647 |
| 6 | 146 | 83 | 64 | 1 | 2 | 0 | 12.510 | 53.998378202664753 |
| 7 | 171 | 96 | 84 | 2 | 2 | 0 | 12.405 | 60.088046402664531 |
| 8 | 172 | 97 | 85 | 1 | 1 | 0 | 12.939 | 66.623501502664567 |
| 9 | 180 | 101 | 91 | 2 | 1 | 0 | 14.671 | 72.934925102664693 |
| 10 | 203 | 114 | 113 | 1 | 1 | 0 | 12.355 | 80.269342602664437 |

Actual attempts verified: 10. Zero means actual input validation was NOT performed.
Past Held pose uses causal sample-and-hold only, not exact synchronized reconstruction. Missing/mismatched rows reset History and remain unavailable. Algorithm C and post-Baseline-release pose support remain outside this task.

Play Mode assertions: PASS. Legacy Baseline/marker/playback/camera checks, 10 repeated Attempt loads, History replay without algorithm/Recorder, and return to legacy. Headless checks do not verify rendered appearance or XR hardware.

## 작업 1 결과 (2026-10-24)

- 실제 Attempt 10개에서 Controller 1,940행과 Ball 1,090행을 읽었다. Held 1,049행을 기존 Motion History에 공급했다.
- 초기 과거 Ball pose가 없는 Controller 14행과 상태 불일치 15행은 보고하고 공급하지 않았다. 새로운 pose나 상태값을 만들지 않았다.
- 0.04초의 기술적 지연 한계를 초과한 row는 없었다. 사용된 과거 pose의 최대 지연은 14.671ms다. 이는 정확한 동기화 pose 또는 연구적으로 검증된 허용 오차를 의미하지 않는다.
- 각 Attempt의 Controller/Ball/metadata 총 30개 원본 파일에 대해 검사 전후 SHA-256 동일성을 확인했다. Reference 파일은 로딩하지 않았다.
- 초기 Attempt 005 파일 잠금은 사용자가 파일을 닫은 후 해결됐으며, 최종 전체 검사에는 포함됐다.
- 사용 중인 원래 Unity Editor는 종료하지 않았다. `Temp/EvaluationReplayInputChecks/UnityFixture`에 Assets/ProjectSettings/Packages를 복사해 Unity 6000.3.24f1에서 검사했다. 실행한 Evaluation C# 소스는 실제 작업 공간과 해시가 동일하다.
- 로그: `Temp/EvaluationReplayInputChecks/FixtureUnity-Complete.log`. 입력 및 Play Mode assertion PASS를 확인했다.
- **환경 예외:** 복제 프로젝트의 초기 UnityEditor.Search index 생성에서 ArgumentOutOfRangeException이 기록됐다. 호출 스택은 UnityEditor.Search이며 본 기능의 assertion은 통과했다. 실행 로그 전체가 오류 없음이라고 해석하면 안 된다.
- Runtime/Editor C# 컴파일은 실제 작업 공간 소스로 다시 확인해 둘 다 exit 0이다. 실제 Game 렌더링·휠 조작·XR/기기 빌드는 검증하지 않았다.

## 사용 방법

1. `Assets/Scenes/ThrowEvaluation.unity`의 Throw Evaluation에서 **Attempt Folder Path**에 Attempt 폴더의 절대 경로 또는 ThrowTelemetry 기준 상대 폴더 이름을 입력한다.
2. **Load Baseline**을 누르면 파일·metadata 확인과 입력 검증, Baseline 표시가 수행된다. 제한 행 수와 원인은 상태/Console에서 확인한다.
3. **Playback Results**는 공·궤적을 재생하면서 Controller row와 과거 Held pose를 순차 공급한다. **Show All**은 재생을 멈추고 완료 비행 경로를 표시한다.
4. Attempt Folder Path를 비우고 Load Baseline을 누르면 기존 프로젝트 샘플 CSV 경로로 돌아간다. Attempt 모드의 Run Proposed는 비활성화돼 있다.

## 작업 2에 남은 항목

- Algorithm C의 Scene 연결 및 현재의 Unity frame 기반 post-release 대기를 CSV replay에 맞추는 처리.
- Evaluation에서 Cancel 결과 처리와 알고리즘의 최소 History 요구 시간 연결.
- Baseline release 이후 Proposed가 더 기다릴 때 필요한 held pose의 근거 있는 공급 방식. 현재 모듈은 이 구간에 Baseline flight pose를 공급하지 않는다.
- 초기 대응 불가 row 및 경계 불일치를 알고리즘 입력 구간에서 어떻게 다룰지 명시하는 후속 작업. 이번에는 해당 row를 생략하고 History 구간을 끊으며, 완전 재현으로 취급하지 않는다.
- Proposed simulation 및 ProposedTelemetry 출력 연결. 이번 작업은 이를 실행하거나 CSV를 생성하지 않았다.
