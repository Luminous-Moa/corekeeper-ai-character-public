# 기계 목록 (scene replay 설계 3판 8.3-10)

core-tests --write-allow가 만든다. 주석을 뺀 소스의 글자 일치로 센다(대략치, 줄 번호는 주석 포함 원문 기준).

## 생성 지점: new AICandidate (합계 100)

| 파일 | 수 — 줄 |
|---|---|
| `AIApproach.cs` | 1 — 14 |
| `AIBase.cs` | 3 — 584, 641, 917 |
| `AIBed.cs` | 1 — 121 |
| `AIBrain.Candidates.Combat.cs` | 14 — 107, 122, 139, 164, 187, 204, 390, 401, 407, 432, 463, 495, 506, 516 |
| `AIBrain.Candidates.Explore.cs` | 2 — 90, 146 |
| `AIBrain.Candidates.Follow.cs` | 3 — 40, 61, 80 |
| `AIBrain.Candidates.Gather.cs` | 8 — 58, 86, 167, 172, 199, 236, 287, 298 |
| `AIBrain.Candidates.cs` | 5 — 28, 35, 38, 270, 382 |
| `AIBrain.Loop.cs` | 2 — 1433, 1439 |
| `AIChoiceFactory.cs` | 1 — 16 |
| `AICombatOptions.cs` | 6 — 83, 88, 92, 97, 99, 112 |
| `AICook.cs` | 6 — 412, 420, 426, 445, 637, 711 |
| `AICraft.cs` | 1 — 258 |
| `AIEdge.Guard.cs` | 7 — 290, 517, 526, 559, 567, 601, 629 |
| `AIEdge.cs` | 5 — 522, 540, 572, 581, 603 |
| `AIExpedition.cs` | 2 — 266, 379 |
| `AIFarm.cs` | 5 — 764, 807, 821, 874, 1015 |
| `AIGathering.cs` | 1 — 140 |
| `AIGrave.cs` | 1 — 184 |
| `AIInventory.cs` | 1 — 206 |
| `AIInventoryMenu.cs` | 1 — 190 |
| `AILife.cs` | 1 — 174 |
| `AIMaintenance.cs` | 7 — 371, 401, 411, 549, 897, 924, 942 |
| `AIPlace.cs` | 1 — 146 |
| `AIPlaces.cs` | 2 — 134, 512 |
| `AISmelt.cs` | 8 — 732, 770, 785, 809, 815, 852, 999, 1023 |
| `AITravel.cs` | 5 — 271, 282, 558, 562, 576 |

## 숫자 형식: {x:F…}, ToString("F…") (합계 731)

| 파일 | 수 |
|---|---|
| `AIActions.cs` | 1 |
| `AIAgents.cs` | 22 |
| `AIAttackSkill.cs` | 10 |
| `AIBase.cs` | 24 |
| `AIBaseProbe.cs` | 11 |
| `AIBed.cs` | 10 |
| `AIBody.Commands.cs` | 20 |
| `AIBody.cs` | 10 |
| `AIBrain.Candidates.Combat.cs` | 91 |
| `AIBrain.Candidates.Explore.cs` | 3 |
| `AIBrain.Candidates.Follow.cs` | 6 |
| `AIBrain.Candidates.Gather.cs` | 14 |
| `AIBrain.Candidates.cs` | 8 |
| `AIBrain.Loop.cs` | 70 |
| `AIBrain.Prep.cs` | 6 |
| `AIBrain.Preparation.cs` | 14 |
| `AIBrain.cs` | 7 |
| `AIBreakSkills.cs` | 6 |
| `AIChargeWatch.cs` | 12 |
| `AIChatScreenLayer.cs` | 3 |
| `AIChestAreas.cs` | 1 |
| `AICombat.cs` | 31 |
| `AICombatOptions.cs` | 5 |
| `AICook.cs` | 7 |
| `AICraft.cs` | 7 |
| `AIDecisions.cs` | 2 |
| `AIDecisionsApi.cs` | 1 |
| `AIEdge.Guard.cs` | 7 |
| `AIEdge.Place.cs` | 1 |
| `AIEdge.Reach.cs` | 2 |
| `AIEdge.cs` | 1 |
| `AIEdgeSkills.cs` | 4 |
| `AIExpCore.cs` | 4 |
| `AIExpedition.cs` | 3 |
| `AIExperience.cs` | 3 |
| `AIFarm.cs` | 18 |
| `AIFrameProf.cs` | 9 |
| `AIGotoSkill.cs` | 6 |
| `AIInspectSkills.cs` | 22 |
| `AIInventory.cs` | 1 |
| `AIKnowledge.cs` | 1 |
| `AIMaintenance.cs` | 4 |
| `AIMemory.cs` | 1 |
| `AIMineSkill.cs` | 6 |
| `AIMoveTrace.cs` | 14 |
| `AINavigator.cs` | 10 |
| `AIObjects.cs` | 2 |
| `AIPlace.cs` | 22 |
| `AIPlaces.cs` | 14 |
| `AIPlanReport.cs` | 3 |
| `AIPlanner.cs` | 13 |
| `AIPlayerSpikeMod.cs` | 9 |
| `AISceneLog.cs` | 1 |
| `AIShortSkills.cs` | 40 |
| `AISkill.cs` | 1 |
| `AISmelt.cs` | 3 |
| `AITestControl.cs` | 6 |
| `AITileReader.cs` | 2 |
| `AITunnel.cs` | 7 |
| `AIVision.cs` | 4 |
| `Core/AIBagText.cs` | 5 |
| `Core/AIBaseGuard.cs` | 11 |
| `Core/AICandidateAssembler.cs` | 1 |
| `Core/AIChargeMath.cs` | 6 |
| `Core/AIChoiceTails.cs` | 2 |
| `Core/AIContinueText.cs` | 1 |
| `Core/AIDoorPass.cs` | 10 |
| `Core/AIExpeditionRules.cs` | 1 |
| `Core/AIFightLog.cs` | 1 |
| `Core/AIFmtProbe.cs` | 3 |
| `Core/AIFollowFar.cs` | 6 |
| `Core/AIGraveRules.cs` | 3 |
| `Core/AIListBrowse.cs` | 2 |
| `Core/AIPlaceGrid.cs` | 9 |
| `Core/AIPressQueue.cs` | 3 |
| `Core/AIRunGate.cs` | 7 |
| `Core/AISettle.cs` | 5 |
| `Core/AISmeltRules.cs` | 1 |
| `Core/AIStepReach.cs` | 8 |

## 시간 문구: 초 전·초째·초 뒤·초 남·초 동안 (합계 79)

| 파일 | 수 |
|---|---|
| `AIBrain.Candidates.Combat.cs` | 16 |
| `AIBrain.Candidates.cs` | 2 |
| `AIBrain.Loop.cs` | 3 |
| `AIBreakSkills.cs` | 3 |
| `AICombat.cs` | 4 |
| `AICook.cs` | 1 |
| `AIFarm.cs` | 2 |
| `AIInventory.cs` | 3 |
| `AIMemory.cs` | 1 |
| `AIMineSkill.cs` | 1 |
| `AIPlanReport.cs` | 1 |
| `AIPlanner.cs` | 2 |
| `AIPlayerSpikeMod.cs` | 1 |
| `AIShortSkills.cs` | 3 |
| `AITunnel.cs` | 1 |
| `Core/AIBagText.cs` | 3 |
| `Core/AIBaseGuard.cs` | 4 |
| `Core/AICandidateAssembler.cs` | 1 |
| `Core/AIChargeMath.cs` | 5 |
| `Core/AIContinueText.cs` | 4 |
| `Core/AIDoorPass.cs` | 2 |
| `Core/AIFightLog.cs` | 1 |
| `Core/AIFollowFar.cs` | 1 |
| `Core/AIListBrowse.cs` | 2 |
| `Core/AIPlaceGrid.cs` | 1 |
| `Core/AIPressQueue.cs` | 1 |
| `Core/AIRender.Common.cs` | 2 |
| `Core/AIRunGate.cs` | 4 |
| `Core/AISmeltRules.cs` | 2 |
| `Core/AIStepReach.cs` | 2 |

## 기술 결과 문장: Finish( (합계 218)

| 파일 | 수 — 줄 |
|---|---|
| `AIAgents.cs` | 9 — 427, 431, 432, 433, 444, 452, 453, 458, 462 |
| `AIAttackSkill.cs` | 6 — 118, 119, 122, 125, 138, 152 |
| `AIBase.cs` | 12 — 1088, 1096, 1105, 1126, 1136, 1137, 1181, 1189, 1197, 1199, 1211, 1224 |
| `AIBed.cs` | 1 — 169 |
| `AIBrain.Candidates.cs` | 1 — 392 |
| `AIBreakSkills.cs` | 8 — 51, 54, 72, 166, 170, 173, 179, 200 |
| `AICombat.cs` | 10 — 750, 869, 871, 879, 924, 928, 933, 946, 950, 960 |
| `AICook.cs` | 13 — 900, 904, 905, 913, 919, 923, 927, 933, 938, 943, 977, 978, 980 |
| `AICraft.cs` | 4 — 870, 878, 883, 921 |
| `AIDecisions.cs` | 2 — 191, 215 |
| `AIEdgeSkills.cs` | 10 — 43, 49, 62, 65, 68, 77, 119, 124, 134, 135 |
| `AIFarm.cs` | 6 — 1245, 1250, 1274, 1302, 1304, 1307 |
| `AIGathering.cs` | 5 — 449, 468, 476, 484, 494 |
| `AIGotoSkill.cs` | 2 — 53, 58 |
| `AIInventory.cs` | 36 — 1133, 1137, 1145, 1151, 1155, 1162, 1168, 1185, 1192, 1194, 1206, 1211, 1213, 1219, 1221, 1230, 1232, 1239, 1248, 1254, 1257, 1259, 1272, 1276, 1278, 1283, 1286, 1307, 1330, 1336, 1338, 1363, 1376, 1377, 1383, 1397 |
| `AIMaintenance.cs` | 16 — 904, 936, 943, 944, 946, 951, 959, 964, 971, 986, 992, 1002, 1008, 1022, 1028 |
| `AIMineSkill.cs` | 5 — 114, 116, 122, 143, 198 |
| `AIPickupSkill.cs` | 6 — 64, 74, 75, 81, 96 |
| `AIPlace.cs` | 2 — 524, 626 |
| `AIPlaces.cs` | 3 — 680, 685, 695 |
| `AIShortSkills.cs` | 16 — 89, 100, 186, 190, 198, 202, 232, 235, 236, 273, 276, 297, 298, 300, 347 |
| `AISkill.cs` | 3 — 105, 112, 115 |
| `AISmelt.cs` | 10 — 968, 979, 987, 993, 1000, 1003, 1014, 1024, 1031, 1050 |
| `AITunnel.cs` | 13 — 736, 775, 780, 794, 799, 1154, 1158, 1173, 1180, 1224, 1263, 1289, 1296 |
| `Core/AICandidateAssembler.cs` | 5 — 251, 260, 263 |
| `Core/AIRunGate.cs` | 8 — 267, 272, 273, 276, 277, 281, 294, 295 |
| `Core/AITunnelSearch.cs` | 6 — 217, 246, 248, 255, 270, 275 |

## 계기: _needReason = (판단을 부르는 이유 문장) (합계 41)

| 파일 | 수 — 줄 |
|---|---|
| `AIBrain.Loop.cs` | 34 — 36, 95, 133, 145, 175, 221, 237, 247, 252, 277, 284, 330, 334, 356, 431, 435, 580, 630, 684, 701, 748, 1015, 1024, 1071, 1089, 1108, 1115, 1121, 1129, 1133, 1141, 1144, 1152, 1163 |
| `AIBrain.cs` | 5 — 55, 218, 357, 413, 508 |
| `AIGoals.cs` | 2 — 47, 258 |

## ECS 직접 읽기 (생성·입력 경로 밖 포함) (합계 1983)

| 파일 | 수 |
|---|---|
| `AIActions.cs` | 9 |
| `AIAgents.cs` | 24 |
| `AIAttackSkill.cs` | 29 |
| `AIBase.cs` | 89 |
| `AIBaseProbe.cs` | 48 |
| `AIBed.cs` | 48 |
| `AIBody.Commands.cs` | 47 |
| `AIBody.cs` | 91 |
| `AIBrain.Candidates.Combat.cs` | 1 |
| `AIBrain.Candidates.Explore.cs` | 1 |
| `AIBrain.Candidates.Follow.cs` | 1 |
| `AIBrain.Candidates.Gather.cs` | 21 |
| `AIBrain.Candidates.cs` | 12 |
| `AIBrain.Loop.cs` | 32 |
| `AIBrain.Prep.cs` | 10 |
| `AIBrain.Preparation.cs` | 1 |
| `AIBreakSkills.cs` | 13 |
| `AICharacterStore.cs` | 51 |
| `AIChargeWatch.cs` | 42 |
| `AIChatHint.cs` | 1 |
| `AIChatWindow.cs` | 1 |
| `AICombat.cs` | 109 |
| `AICombatOptions.cs` | 6 |
| `AICook.cs` | 55 |
| `AICraft.cs` | 120 |
| `AIDecisions.cs` | 10 |
| `AIDecisionsApi.cs` | 2 |
| `AIDoorFacts.cs` | 16 |
| `AIEdge.Guard.cs` | 15 |
| `AIEdge.Place.cs` | 3 |
| `AIEdge.Reach.cs` | 27 |
| `AIEdge.cs` | 17 |
| `AIExpCore.cs` | 8 |
| `AIExpedition.cs` | 6 |
| `AIExperience.cs` | 43 |
| `AIFarm.cs` | 64 |
| `AIGathering.cs` | 48 |
| `AIGearState.cs` | 11 |
| `AIGrave.cs` | 23 |
| `AIHandLease.cs` | 4 |
| `AIInfoSnapshot.cs` | 39 |
| `AIInspectSkills.cs` | 5 |
| `AIInventory.cs` | 189 |
| `AIInventoryMenu.cs` | 15 |
| `AIKnowledge.cs` | 67 |
| `AILife.cs` | 2 |
| `AIMaintenance.cs` | 71 |
| `AIMemory.cs` | 10 |
| `AIMineSkill.cs` | 3 |
| `AIMoveTrace.cs` | 12 |
| `AINavigator.cs` | 21 |
| `AIObjects.cs` | 36 |
| `AIObservation.cs` | 33 |
| `AIPickupSkill.cs` | 12 |
| `AIPlace.cs` | 28 |
| `AIPlaces.cs` | 9 |
| `AIPlanReport.cs` | 5 |
| `AIPlanner.cs` | 2 |
| `AIPlayerSpikeMod.cs` | 71 |
| `AIPlayerSpikePatches.cs` | 2 |
| `AISceneLog.cs` | 8 |
| `AIShortSkills.cs` | 34 |
| `AISmelt.cs` | 49 |
| `AITestControl.cs` | 13 |
| `AITestWorldEdit.cs` | 10 |
| `AITileReader.cs` | 33 |
| `AITravel.cs` | 3 |
| `AITunnel.cs` | 6 |
| `AIWCapture.cs` | 5 |
| `AIWText.cs` | 1 |
| `AIWorldFacts.cs` | 9 |
| `AIWorldSettings.cs` | 3 |
| `Core/AIAvoidZones.cs` | 1 |
| `Core/AICandidateAssembler.cs` | 1 |
| `Core/AIExpeditionRules.cs` | 1 |
| `Core/AIExtraGoals.cs` | 1 |
| `Core/AIFieldChoices.cs` | 6 |
| `Core/AIFmt.cs` | 1 |
| `Core/AIGearWear.cs` | 1 |
| `Core/AIInstallMark.cs` | 2 |
| `Core/AIPickupOptions.cs` | 1 |
| `Core/AISceneRebuild.cs` | 2 |
| `Core/AITravelRules.cs` | 1 |

## 선택지 문구 쓰기·문구로 판단: .desc =, desc.Contains… (합계 47)

| 파일 | 수 |
|---|---|
| `AIBase.cs` | 2 |
| `AIBrain.Candidates.Combat.cs` | 14 |
| `AIBrain.Candidates.cs` | 7 |
| `AIBrain.Loop.cs` | 9 |
| `AICombatOptions.cs` | 1 |
| `AIInventoryMenu.cs` | 1 |
| `AILife.cs` | 1 |
| `Core/AICandidateAssembler.cs` | 4 |
| `Core/AIChoiceTails.cs` | 3 |
| `Core/AIContinueText.cs` | 2 |
| `Core/AIFieldChoices.cs` | 3 |

## 정적 상태(바뀌는 static 필드) (합계 142)

| 파일 | 수 |
|---|---|
| `AIAgents.cs` | 7 |
| `AIBody.cs` | 1 |
| `AIBrain.Loop.cs` | 1 |
| `AIBrain.Preparation.cs` | 6 |
| `AIBrain.Window.cs` | 1 |
| `AIBrain.cs` | 2 |
| `AIChargeWatch.cs` | 4 |
| `AIChatHint.cs` | 7 |
| `AIChatScreenLayer.cs` | 2 |
| `AIChatWindow.cs` | 11 |
| `AICombat.cs` | 3 |
| `AICompactFont.cs` | 5 |
| `AICraft.cs` | 1 |
| `AIDecisions.cs` | 4 |
| `AIDecisionsApi.cs` | 4 |
| `AIEdge.Reach.cs` | 1 |
| `AIEdge.cs` | 1 |
| `AIExpCore.cs` | 1 |
| `AIExpedition.cs` | 1 |
| `AIFarm.cs` | 1 |
| `AIFrameProf.cs` | 10 |
| `AIInfoPanel.cs` | 2 |
| `AIInventoryMenu.cs` | 1 |
| `AILiveWorld.cs` | 1 |
| `AIMemory.cs` | 1 |
| `AIMoveTrace.cs` | 5 |
| `AIPlanner.cs` | 2 |
| `AIPlayerSpikeMod.cs` | 9 |
| `AIPlayerSpikePatches.cs` | 2 |
| `AISceneLog.cs` | 22 |
| `AISmelt.cs` | 3 |
| `AITravel.cs` | 2 |
| `AITunnel.cs` | 1 |
| `AIVision.cs` | 3 |
| `AIWCapture.cs` | 5 |
| `AIWState.cs` | 9 |

## 캐시 후보(시각·캐시·기억 이름의 필드) (합계 255)

| 파일 | 수 |
|---|---|
| `AIAgents.cs` | 3 |
| `AIAttackSkill.cs` | 10 |
| `AIBase.cs` | 4 |
| `AIBed.cs` | 7 |
| `AIBrain.Candidates.Explore.cs` | 6 |
| `AIBrain.Candidates.cs` | 1 |
| `AIBrain.Loop.cs` | 23 |
| `AIBrain.Preparation.cs` | 3 |
| `AIBrain.cs` | 33 |
| `AIBreakSkills.cs` | 4 |
| `AICombat.cs` | 11 |
| `AICook.cs` | 6 |
| `AICraft.cs` | 5 |
| `AIEdge.Reach.cs` | 2 |
| `AIFarm.cs` | 7 |
| `AIGathering.cs` | 4 |
| `AIGoals.cs` | 3 |
| `AIInfoPanel.cs` | 6 |
| `AIInventory.cs` | 6 |
| `AIMemory.cs` | 3 |
| `AIMineSkill.cs` | 2 |
| `AINavigator.cs` | 17 |
| `AIObjects.cs` | 3 |
| `AIPlace.cs` | 6 |
| `AIPlanReport.cs` | 1 |
| `AIPlanner.cs` | 54 |
| `AISceneLog.cs` | 5 |
| `AIShortSkills.cs` | 9 |
| `AISkill.cs` | 3 |
| `AISmelt.cs` | 3 |
| `AIVision.cs` | 2 |
| `AIWText.cs` | 3 |

