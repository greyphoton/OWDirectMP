using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OWDirectMP.Shared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OWDirectMP.Mod
{
    public static class SharedWorldManager
    {
        private sealed class RemoteRaftState
        {
            public RaftSyncPacket Packet = null!;
            public float LastReceiveTime;
            public bool ForcesDisabled;
        }

        private static readonly Dictionary<string, AbstractDoor> _doors = new Dictionary<string, AbstractDoor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiInterfaceSlot> _slots = new Dictionary<string, NomaiInterfaceSlot>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiInterfaceOrb> _orbs = new Dictionary<string, NomaiInterfaceOrb>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Campfire> _campfires = new Dictionary<string, Campfire>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CageElevator> _elevators = new Dictionary<string, CageElevator>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamCandle> _candles = new Dictionary<string, DreamCandle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AbstractGhostDoorInterface> _ghostDoors = new Dictionary<string, AbstractGhostDoorInterface>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OWItemSocket> _itemSockets = new Dictionary<string, OWItemSocket>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OWItem> _items = new Dictionary<string, OWItem>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RaftController> _rafts = new Dictionary<string, RaftController>(StringComparer.Ordinal);
        private static readonly Dictionary<RaftController, string> _stableIdByRaft = new Dictionary<RaftController, string>();
        private static readonly Dictionary<string, DreamRaftController> _dreamRafts = new Dictionary<string, DreamRaftController>(StringComparer.Ordinal);
        private static readonly Dictionary<DreamRaftController, string> _stableIdByDreamRaft = new Dictionary<DreamRaftController, string>();
        private static readonly Dictionary<string, RaftCarrier> _raftCarriers = new Dictionary<string, RaftCarrier>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RaftDock> _raftDocks = new Dictionary<string, RaftDock>(StringComparer.Ordinal);
        private static readonly Dictionary<string, GhostAirlock> _ghostAirlocks = new Dictionary<string, GhostAirlock>(StringComparer.Ordinal);
        private static readonly Dictionary<string, PictureFrameDoorInterface> _pictureFrames = new Dictionary<string, PictureFrameDoorInterface>(StringComparer.Ordinal);
        private static readonly Dictionary<string, LightCodeDoor> _lightCodeDoors = new Dictionary<string, LightCodeDoor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamObjectProjector> _dreamProjectors = new Dictionary<string, DreamObjectProjector>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamObjectProjection> _dreamProjections = new Dictionary<string, DreamObjectProjection>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamTorchRealityProjector> _torchProjectors = new Dictionary<string, DreamTorchRealityProjector>(StringComparer.Ordinal);
        private static readonly Dictionary<string, HatchController> _shipHatches = new Dictionary<string, HatchController>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ShipTractorBeamSwitch> _tractorBeams = new Dictionary<string, ShipTractorBeamSwitch>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AbstractGhostElevatorInterface> _ghostElevators = new Dictionary<string, AbstractGhostElevatorInterface>(StringComparer.Ordinal);
        private static readonly Dictionary<string, PrisonCellElevator> _prisonElevators = new Dictionary<string, PrisonCellElevator>(StringComparer.Ordinal);
        private static readonly Dictionary<string, WineCellarSwitch> _wineSwitches = new Dictionary<string, WineCellarSwitch>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiMultiPartDoor> _nomaiDoors = new Dictionary<string, NomaiMultiPartDoor>(StringComparer.Ordinal);
        private static readonly Dictionary<string, SlideProjector> _slideProjectors = new Dictionary<string, SlideProjector>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Elevator> _linearElevators = new Dictionary<string, Elevator>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiElevator> _nomaiElevators = new Dictionary<string, NomaiElevator>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DreamTorch> _dreamTorches = new Dictionary<string, DreamTorch>(StringComparer.Ordinal);
        private static readonly Dictionary<string, OldDreamCandle> _oldDreamCandles = new Dictionary<string, OldDreamCandle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, HauntedCandle> _hauntedCandles = new Dictionary<string, HauntedCandle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, NomaiGateway> _nomaiGateways = new Dictionary<string, NomaiGateway>(StringComparer.Ordinal);
        private static readonly Dictionary<string, SarcophagusController> _sarcophagi = new Dictionary<string, SarcophagusController>(StringComparer.Ordinal);
        private static readonly Dictionary<string, EclipseCodeController3> _eclipseCodes = new Dictionary<string, EclipseCodeController3>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RotaryDial> _rotaryDials = new Dictionary<string, RotaryDial>(StringComparer.Ordinal);
        private static readonly Dictionary<string, GhostBrain> _ghostBrains = new Dictionary<string, GhostBrain>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RemoteGhostState> _remoteGhostStates = new Dictionary<string, RemoteGhostState>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (int State, float Time)> _recentRemoteApplyTimes = new Dictionary<string, (int, float)>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (int State, float Time)> _recentLocalSendTimes = new Dictionary<string, (int, float)>(StringComparer.Ordinal);

        private sealed class RemoteGhostState
        {
            public GhostSyncPacket Packet = null!;
            public float LastReceiveTime;
            public Vector3 SmoothedPos;
            public Quaternion SmoothedRot = Quaternion.identity;
            public bool HasSmoothed;
            public int LastAnimActionState = -1;
            public bool LastGrabbing;
        }

        // Persistent loop state (re-applied if local player dies & respawns mid-session)
        private static readonly Dictionary<string, WorldObjectStatePacket> _knownWorldStates = new Dictionary<string, WorldObjectStatePacket>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ItemSocketSyncPacket> _knownSocketStates = new Dictionary<string, ItemSocketSyncPacket>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RemoteRaftState> _remoteRaftStates = new Dictionary<string, RemoteRaftState>(StringComparer.Ordinal);

        // Cached reflection handles
        private static readonly MethodInfo? GhostAirlockOnOpen = AccessTools.Method(typeof(GhostAirlock), "OnOpen");
        private static readonly MethodInfo? GhostAirlockOnClose = AccessTools.Method(typeof(GhostAirlock), "OnClose");
        private static readonly MethodInfo? GhostAirlockOnRotate = AccessTools.Method(typeof(GhostAirlock), "OnRotate");
        private static readonly FieldInfo? GhostAirlockInterfaceField = AccessTools.Field(typeof(GhostAirlock), "_interface");
        private static readonly FieldInfo? GhostAirlockInnerDoorField = AccessTools.Field(typeof(GhostAirlock), "_innerDoor");
        private static readonly FieldInfo? GhostAirlockOuterDoorField = AccessTools.Field(typeof(GhostAirlock), "_outerDoor");
        private static readonly FieldInfo? GhostAirlockAtmosphereVolField = AccessTools.Field(typeof(GhostAirlock), "_atmosphereVolume");
        private static readonly FieldInfo? GhostAirlockPressurizedField = AccessTools.Field(typeof(GhostAirlock), "_pressurized");
        private static readonly FieldInfo? GhostAirlockBothDoorsClosedField = AccessTools.Field(typeof(GhostAirlock), "_bothDoorsClosed");

        private static readonly MethodInfo? PictureFrameToggle = AccessTools.Method(typeof(PictureFrameDoorInterface), "ToggleOpenState");
        private static readonly MethodInfo? PictureFrameUpdatePrompt = AccessTools.Method(typeof(PictureFrameDoorInterface), "UpdatePrompt");
        private static readonly FieldInfo? PictureFrameDoorField = AccessTools.Field(typeof(PictureFrameDoorInterface), "_door");

        private static readonly MethodInfo? GhostDoorCallOpen = AccessTools.Method(typeof(AbstractGhostDoorInterface), "CallOpenEvent");
        private static readonly MethodInfo? GhostDoorCallClose = AccessTools.Method(typeof(AbstractGhostDoorInterface), "CallCloseEvent");

        private static readonly MethodInfo? LightCodeDoorSetActive = AccessTools.Method(typeof(LightCodeDoor), "SetActive", new[] { typeof(bool) });

        private static readonly FieldInfo? RaftLightSensorsField = AccessTools.Field(typeof(RaftController), "_lightSensors");
        private static readonly FieldInfo? RaftMovingToTargetField = AccessTools.Field(typeof(RaftController), "_movingToTarget");
        private static readonly FieldInfo? RaftForceApplierField = AccessTools.Field(typeof(RaftController), "_forceApplier");
        private static readonly FieldInfo? RaftControllerDockField = AccessTools.Field(typeof(RaftController), "_dock");
        private static readonly MethodInfo? RaftUnsuspendMethod = AccessTools.Method(typeof(RaftController), "Unsuspend");
        private static readonly MethodInfo? RaftCarrierOnEntryMethod = AccessTools.Method(typeof(RaftCarrier), "OnEntry", new[] { typeof(GameObject) });
        private static readonly MethodInfo? RaftDockOnPressInteractMethod = AccessTools.Method(typeof(RaftDock), "OnPressInteract");
        private static readonly FieldInfo? RaftDockStartRaftField = AccessTools.Field(typeof(RaftDock), "_startRaft");
        private static readonly MethodInfo? RaftDockUndockAfterDelayMethod = AccessTools.Method(typeof(RaftDock), "UndockRaftAfterDelay");
        private static readonly FieldInfo? RaftCarrierRaftField = AccessTools.Field(typeof(RaftCarrier), "_raft");
        private static readonly FieldInfo? RaftCarrierStateField = AccessTools.Field(typeof(RaftCarrier), "_state");
        private static readonly FieldInfo? DreamRaftBodyField = AccessTools.Field(typeof(DreamRaftController), "_raftBody");
        private static readonly FieldInfo? DreamRaftTurboSensorField = AccessTools.Field(typeof(DreamRaftController), "_turboSensor");
        private static readonly FieldInfo? OWRigidbodyCurrentAngVelField = AccessTools.Field(typeof(OWRigidbody), "_currentAngularVelocity");
        private static readonly MethodInfo? OWRigidbodyUnsuspendImmediateMethod = AccessTools.Method(typeof(OWRigidbody), "UnsuspendImmediate", new[] { typeof(bool) });

        private static readonly MethodInfo? HatchOpenMethod = AccessTools.Method(typeof(HatchController), "OpenHatch");
        private static readonly MethodInfo? HatchCloseMethod = AccessTools.Method(typeof(HatchController), "CloseHatch");
        private static readonly FieldInfo? HatchObjectField = AccessTools.Field(typeof(HatchController), "_hatchObject");
        private static readonly FieldInfo? HatchTransformField = AccessTools.Field(typeof(HatchController), "_hatch");
        private static readonly FieldInfo? HatchOpenTimeField = AccessTools.Field(typeof(HatchController), "_hatchOpenTime");
        private static readonly FieldInfo? HatchOpeningField = AccessTools.Field(typeof(HatchController), "_hatchOpening");
        private static readonly FieldInfo? HatchClosingField = AccessTools.Field(typeof(HatchController), "_hatchClosing");
        private static readonly FieldInfo? HatchTimeSinceRotField = AccessTools.Field(typeof(HatchController), "_timeSinceRotation");
        private static readonly FieldInfo? HatchClosedQuatField = AccessTools.Field(typeof(HatchController), "_hatchClosedQuaternion");
        private static readonly FieldInfo? HatchOpenedQuatField = AccessTools.Field(typeof(HatchController), "_hatchOpenedQuaternion");
        private static readonly FieldInfo? HatchInteractVolField = AccessTools.Field(typeof(HatchController), "_interactVolume");
        private static readonly FieldInfo? InteractZonePlayerCamField = AccessTools.Field(typeof(InteractZone), "_playerCam");
        private static readonly FieldInfo? InteractZoneFocusedField = AccessTools.Field(typeof(InteractZone), "_focused");
        private static readonly FieldInfo? InteractReceiverOwColliderField = AccessTools.Field(typeof(InteractReceiver), "_owCollider");
        private static readonly FieldInfo? DreamWorldLastUsedRaftProjField = AccessTools.Field(typeof(DreamWorldController), "_lastUsedRaftProjector");
        private static readonly FieldInfo? DreamRaftProjField = AccessTools.Field(typeof(DreamRaftProjector), "_dreamRaftProjection");

        private static readonly MethodInfo? GhostElevCallUp = AccessTools.Method(typeof(AbstractGhostElevatorInterface), "CallOnUpEvent");
        private static readonly MethodInfo? GhostElevCallDown = AccessTools.Method(typeof(AbstractGhostElevatorInterface), "CallOnDownEvent");

        private static readonly FieldInfo? CageElevFromIdxField = AccessTools.Field(typeof(CageElevator), "_currentFromIdx");
        private static readonly FieldInfo? CageElevDestIdxField = AccessTools.Field(typeof(CageElevator), "_currentDestinationIdx");
        private static readonly FieldInfo? CageElevDestinationsField = AccessTools.Field(typeof(CageElevator), "_destinations");
        private static readonly FieldInfo? CageElevGhostInterfaceField = AccessTools.Field(typeof(CageElevator), "_ghostInterface");
        private static readonly FieldInfo? CageElevOneShotAudioField = AccessTools.Field(typeof(CageElevator), "_oneShotAudio");
        private static readonly FieldInfo? CageElevHasWarpField = AccessTools.Field(typeof(CageElevator), "_hasWarp");
        private static readonly FieldInfo? CageElevWillPassWarpField = AccessTools.Field(typeof(CageElevator), "_willPassWarp");
        private static readonly FieldInfo? CageElevHasPassedWarpField = AccessTools.Field(typeof(CageElevator), "_hasPassedWarp");
        private static readonly PropertyInfo? CageElevTeleportChainsProp = AccessTools.Property(typeof(CageElevator), "teleportChainsActive");
        private static readonly FieldInfo? ElevatorGearGoingDownField = AccessTools.Field(typeof(ElevatorGearInterface), "_goingDown");
        private static readonly MethodInfo? EclipseElevSetStartPosMethod = AccessTools.Method(typeof(EclipseElevatorController), "SetStartingPosition", new[] { typeof(bool) });
        private static readonly MethodInfo? CageElevSetReachedMethod = AccessTools.Method(typeof(CageElevator), "SetReached", new[] { typeof(bool), typeof(bool), typeof(bool) });
        private static readonly MethodInfo? CageElevGoToFloorMethod = AccessTools.Method(typeof(CageElevator), "GoToFloor", new[] { typeof(int) });
        private static readonly MethodInfo? CageElevUpdateChainsMethod = AccessTools.Method(typeof(CageElevator), "UpdateChainVisuals");

        private static readonly FieldInfo? LinearElevStartPosField = AccessTools.Field(typeof(Elevator), "_startLocalPos");
        private static readonly FieldInfo? LinearElevEndPosField = AccessTools.Field(typeof(Elevator), "_endLocalPos");
        private static readonly FieldInfo? LinearElevGoingToEndField = AccessTools.Field(typeof(Elevator), "_goingToTheEnd");
        private static readonly FieldInfo? LinearElevInitPosField = AccessTools.Field(typeof(Elevator), "_initLocalPos");
        private static readonly FieldInfo? LinearElevTargetPosField = AccessTools.Field(typeof(Elevator), "_targetLocalPos");
        private static readonly FieldInfo? LinearElevHasGoneUpField = AccessTools.Field(typeof(Elevator), "_hasGoneUp");
        private static readonly FieldInfo? LinearElevInteractVolField = AccessTools.Field(typeof(Elevator), "_interactVolume");
        private static readonly FieldInfo? LinearElevAudioLPField = AccessTools.Field(typeof(Elevator), "_owAudioSourceLP");
        private static readonly MethodInfo? LinearElevStartLiftMethod = AccessTools.Method(typeof(Elevator), "StartLift");

        private static readonly FieldInfo? NomaiElevRootField = AccessTools.Field(typeof(NomaiElevator), "_elevatorRoot");
        private static readonly FieldInfo? NomaiElevStartLowerPosField = AccessTools.Field(typeof(NomaiElevator), "_startingLowerPosition");
        private static readonly FieldInfo? NomaiElevGainField = AccessTools.Field(typeof(NomaiElevator), "_elevationGain");
        private static readonly FieldInfo? NomaiElevSpeedField = AccessTools.Field(typeof(NomaiElevator), "_speed");
        private static readonly FieldInfo? NomaiElevGoingUpField = AccessTools.Field(typeof(NomaiElevator), "_goingUp");
        private static readonly FieldInfo? NomaiElevGoingDownField = AccessTools.Field(typeof(NomaiElevator), "_goingDown");
        private static readonly FieldInfo? NomaiElevAudioField = AccessTools.Field(typeof(NomaiElevator), "_audioSource");
        private static readonly MethodInfo? NomaiElevUpMethod = AccessTools.Method(typeof(NomaiElevator), "OnUpSwitchTriggered", new[] { typeof(NomaiInterfaceSlot) });
        private static readonly MethodInfo? NomaiElevDownMethod = AccessTools.Method(typeof(NomaiElevator), "OnDownSwitchTriggered", new[] { typeof(NomaiInterfaceSlot) });

        private static readonly MethodInfo? PrisonElevCallToFloor = AccessTools.Method(typeof(PrisonCellElevator), "CallElevatorToFloor", new[] { typeof(int) });
        private static readonly FieldInfo? PrisonElevTargetFloorField = AccessTools.Field(typeof(PrisonCellElevator), "_targetFloorIndex");
        private static readonly FieldInfo? PrisonElevFloorsField = AccessTools.Field(typeof(PrisonCellElevator), "_floors");
        private static readonly FieldInfo? PrisonElevLoopAudioField = AccessTools.Field(typeof(PrisonCellElevator), "_loopingAudio");
        private static readonly MethodInfo? PrisonElevSuspendAtTargetMethod = AccessTools.Method(typeof(PrisonCellElevator), "SuspendAtTargetFloor", new[] { typeof(bool) });
        private static readonly MethodInfo? PrisonElevTryOpenDoorMethod = AccessTools.Method(typeof(PrisonCellElevator), "TryOpenDoor");

        private static readonly FieldInfo? NomaiOrbOccupiedSlotField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_occupiedSlot");
        private static readonly FieldInfo? NomaiOrbDraggingField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_isBeingDragged");
        private static readonly FieldInfo? NomaiOrbSlotsField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_slots");
        private static readonly FieldInfo? NomaiOrbBodyField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_orbBody");
        private static readonly FieldInfo? NomaiOrbFreezeZField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_freezeLocalZAxis");
        private static readonly FieldInfo? NomaiOrbOrigZField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_origLocalZPos");
        private static readonly FieldInfo? NomaiOrbParentBodyField = AccessTools.Field(typeof(NomaiInterfaceOrb), "_parentBody");
        private static readonly FieldInfo? NomaiSlotRadiusField = AccessTools.Field(typeof(NomaiInterfaceSlot), "_radius");
        private static readonly FieldInfo? NomaiSlotExitRadiusField = AccessTools.Field(typeof(NomaiInterfaceSlot), "_exitRadius");
        private static readonly MethodInfo? NomaiOrbCheckCollisionMethod = AccessTools.Method(typeof(NomaiInterfaceOrb), "CheckSlotCollision", new[] { typeof(bool) });

        private static readonly FieldInfo? OldCandleLitField = AccessTools.Field(typeof(OldDreamCandle), "_lit");
        private static readonly FieldInfo? OldCandleObjectsField = AccessTools.Field(typeof(OldDreamCandle), "_objectsVisibleInLight");
        private static readonly FieldInfo? OldCandleLinkedLightsField = AccessTools.Field(typeof(OldDreamCandle), "_linkedLightControllers");
        private static readonly FieldInfo? OldCandleMainLightField = AccessTools.Field(typeof(OldDreamCandle), "_candleLightController");
        private static readonly FieldInfo? OldCandleParticlesField = AccessTools.Field(typeof(OldDreamCandle), "_candleParticles");
        private static readonly MethodInfo? OldCandleParticlesPlayMethod = OldCandleParticlesField?.FieldType.GetMethod("Play", Type.EmptyTypes);
        private static readonly MethodInfo? OldCandleParticlesStopMethod = OldCandleParticlesField?.FieldType.GetMethod("Stop", Type.EmptyTypes);
        private static readonly FieldInfo? OldCandleLensFlareField = AccessTools.Field(typeof(OldDreamCandle), "_lensFlare");
        private static readonly FieldInfo? OldCandleInteractField = AccessTools.Field(typeof(OldDreamCandle), "_interactReceiver");
        private static readonly FieldInfo? OldCandleAudioVolField = AccessTools.Field(typeof(OldDreamCandle), "_audioVolume");
        private static readonly FieldInfo? OldCandleLitEventField = AccessTools.Field(typeof(OldDreamCandle), "OnOldDreamCandleLit");
        private static readonly MethodInfo? OldCandleUpdatePromptMethod = AccessTools.Method(typeof(OldDreamCandle), "UpdatePrompt");

        private static readonly FieldInfo? HauntedCandleObjectsField = AccessTools.Field(typeof(HauntedCandle), "_objectsVisibleInLight");
        private static readonly FieldInfo? HauntedCandleLightsField = AccessTools.Field(typeof(HauntedCandle), "_lights");
        private static readonly FieldInfo? HauntedCandleLastFadeField = AccessTools.Field(typeof(HauntedCandle), "_lastFadeTime");
        private static readonly FieldInfo? HauntedCandleLitEventField = AccessTools.Field(typeof(HauntedCandle), "OnOldDreamCandleLit");

        private static readonly FieldInfo? NomaiGatewayOpenField = AccessTools.Field(typeof(NomaiGateway), "_open");
        private static readonly MethodInfo? NomaiGatewayOpenMethod = AccessTools.Method(typeof(NomaiGateway), "OpenGate", new[] { typeof(NomaiInterfaceSlot) });
        private static readonly MethodInfo? NomaiGatewayCloseMethod = AccessTools.Method(typeof(NomaiGateway), "CloseGate", new[] { typeof(NomaiInterfaceSlot) });
        private static readonly FieldInfo? SarcophagusIsOpenField = AccessTools.Field(typeof(SarcophagusController), "_isOpen");
        private static readonly FieldInfo? SarcophagusSlightlyOpenField = AccessTools.Field(typeof(SarcophagusController), "_isSlightlyOpen");
        private static readonly FieldInfo? SarcophagusAnimField = AccessTools.Field(typeof(SarcophagusController), "_sarcophagusAnimation");
        private static readonly FieldInfo? SarcophagusInteractField = AccessTools.Field(typeof(SarcophagusController), "_interactReceiver");
        private static readonly FieldInfo? SarcophagusMindProjField = AccessTools.Field(typeof(SarcophagusController), "_mindProjector");
        private static readonly FieldInfo? SarcophagusQuietAudioField = AccessTools.Field(typeof(SarcophagusController), "_quietAudioVolume");
        private static readonly FieldInfo? SarcophagusTunnelSwapField = AccessTools.Field(typeof(SarcophagusController), "_tunnelSwapVolume");
        private static readonly FieldInfo? SarcophagusTunnelEntryField = AccessTools.Field(typeof(SarcophagusController), "_tunnelEntrywayTrigger");
        private static readonly FieldInfo? SarcophagusAttemptOpenField = AccessTools.Field(typeof(SarcophagusController), "_attemptOpenAfterDelay");
        private static readonly MethodInfo? SarcophagusOnPressInteractMethod = AccessTools.Method(typeof(SarcophagusController), "OnPressInteract");

        private static readonly FieldInfo? EclipseCodeCurrentIdxField = AccessTools.Field(typeof(EclipseCodeController3), "_currentFromIdx");
        private static readonly FieldInfo? EclipseCodeDialsField = AccessTools.Field(typeof(EclipseCodeController3), "_dials");
        private static readonly FieldInfo? EclipseCodeSensorRootField = AccessTools.Field(typeof(EclipseCodeController3), "_lightSensorRoot");
        private static readonly FieldInfo? EclipseCodeGearField = AccessTools.Field(typeof(EclipseCodeController3), "_gearInterface");
        private static readonly FieldInfo? RotaryDialSymbolField = AccessTools.Field(typeof(RotaryDial), "_symbolSelected");
        private static readonly FieldInfo? RotaryDialNbSymbolsField = AccessTools.Field(typeof(RotaryDial), "_nbSymbols");
        private static readonly MethodInfo? RotaryDialInstantRotateMethod = AccessTools.Method(typeof(RotaryDial), "InstantRotate");

        private static readonly MethodInfo? WineSwitchOnPressInteract = AccessTools.Method(typeof(WineCellarSwitch), "OnPressInteract");
        private static readonly MethodInfo? TorchOnDetectLight = AccessTools.Method(typeof(DreamTorchRealityProjector), "OnDetectLight");
        private static readonly MethodInfo? TorchOnDetectDarkness = AccessTools.Method(typeof(DreamTorchRealityProjector), "OnDetectDarkness");

        private static readonly MethodInfo? SlideProjectorNextSlideMethod = AccessTools.Method(typeof(SlideProjector), "NextSlide");
        private static readonly MethodInfo? SlideProjectorPrevSlideMethod = AccessTools.Method(typeof(SlideProjector), "PreviousSlide");

        private static readonly FieldInfo? SingleLightSensorIlluminatedField = AccessTools.Field(typeof(SingleLightSensor), "_illuminated");
        private static readonly FieldInfo? SingleLightSensorDetectFlashlightField = AccessTools.Field(typeof(SingleLightSensor), "_detectFlashlight");
        private static readonly FieldInfo? SingleLightSensorDetectDreamLanternsField = AccessTools.Field(typeof(SingleLightSensor), "_detectDreamLanterns");
        private static readonly FieldInfo? SingleLightSensorMaxDistanceField = AccessTools.Field(typeof(SingleLightSensor), "_maxDistance");
        private static readonly FieldInfo? SingleLightSensorCheckOcclusionField = AccessTools.Field(typeof(SingleLightSensor), "_checkForOcclusion");
        private static readonly FieldInfo? SingleLightSensorDirectionalField = AccessTools.Field(typeof(SingleLightSensor), "_directionalSensor");
        private static readonly FieldInfo? SingleLightSensorLocalDirField = AccessTools.Field(typeof(SingleLightSensor), "_localDirection");
        private static readonly FieldInfo? SingleLightSensorDetectionAngleField = AccessTools.Field(typeof(SingleLightSensor), "_detectionAngle");
        private static readonly FieldInfo? SingleLightSensorLocalOffsetField = AccessTools.Field(typeof(SingleLightSensor), "_localSensorOffset");
        private static readonly MethodInfo? SingleLightSensorCheckOcclusionMethod = AccessTools.Method(typeof(SingleLightSensor), "CheckOcclusion", new[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(bool) });

        private static bool _messengersRegistered;

        private static readonly FieldInfo? AttachLockTurningField = AccessTools.Field(typeof(PlayerAttachPoint), "_lockPlayerTurning");
        private static readonly FieldInfo? AttachMatchRotField = AccessTools.Field(typeof(PlayerAttachPoint), "_matchRotation");
        private static readonly FieldInfo? AttachCenterCameraField = AccessTools.Field(typeof(PlayerAttachPoint), "_centerCamera");
        private static readonly FieldInfo? AttachPlayerTfField = AccessTools.Field(typeof(PlayerAttachPoint), "_playerTransform");
        private static readonly FieldInfo? AttachPlayerBodyField = AccessTools.Field(typeof(PlayerAttachPoint), "_playerOWRigidbody");
        private static readonly FieldInfo? AttachPlayerCtrlField = AccessTools.Field(typeof(PlayerAttachPoint), "_playerController");
        private static readonly FieldInfo? AttachFpsCamField = AccessTools.Field(typeof(PlayerAttachPoint), "_fpsCamController");
        private static readonly FieldInfo? PlayerCtrlMovementLockedField = AccessTools.Field(typeof(PlayerCharacterController), "_isMovementLocked");
        private static readonly FieldInfo? PlayerCtrlTurningLockedField = AccessTools.Field(typeof(PlayerCharacterController), "_isTurningLocked");
        private static readonly FieldInfo? PlayerCtrlAlignedToForceField = AccessTools.Field(typeof(PlayerCharacterController), "_isAlignedToForce");
        private static readonly FieldInfo? PlayerCtrlTumblingField = AccessTools.Field(typeof(PlayerCharacterController), "_isTumbling");
        private static readonly FieldInfo? PlayerCtrlStaggeredField = AccessTools.Field(typeof(PlayerCharacterController), "_isStaggered");
        private static readonly FieldInfo? PlayerCamSnappingField = AccessTools.Field(typeof(PlayerCameraController), "_isSnapping");
        private static readonly FieldInfo? PlayerCamLockedOnField = AccessTools.Field(typeof(PlayerCameraController), "_isLockedOn");
        private static readonly FieldInfo? PlayerStateAttachedField = AccessTools.Field(typeof(PlayerState), "_isAttached");
        private static readonly FieldInfo? PlayerStateAlignedWithField = AccessTools.Field(typeof(PlayerState), "_alignedWithField");
        private static readonly FieldInfo? PlayerStateUsingShipCompField = AccessTools.Field(typeof(PlayerState), "_usingShipComputer");
        private static readonly FieldInfo? PlayerStateMapViewField = AccessTools.Field(typeof(PlayerState), "_mapView");
        private static readonly FieldInfo? PlayerStateInLandingViewField = AccessTools.Field(typeof(PlayerState), "_inLandingView");
        private static readonly FieldInfo? PlayerStateInConvField = AccessTools.Field(typeof(PlayerState), "_inConversation");
        private static readonly FieldInfo? PlayerStateCamLockedField = AccessTools.Field(typeof(PlayerState), "_isCameraLockedOn");
        private static readonly FieldInfo? PlayerStateSleepingCampfireField = AccessTools.Field(typeof(PlayerState), "_isSleepingAtCampfire");
        private static readonly FieldInfo? PlayerStateSleepingDreamField = AccessTools.Field(typeof(PlayerState), "_isSleepingAtDreamCampfire");
        private static readonly FieldInfo? PlayerStateFastForwardingField = AccessTools.Field(typeof(PlayerState), "_isFastForwarding");
        private static readonly FieldInfo? PlayerStateViewingProjectorField = AccessTools.Field(typeof(PlayerState), "_viewingProjector");
        private static readonly FieldInfo? BaseInputCurrentModeField = AccessTools.Field(typeof(BaseInputManager), "_currentInputMode");
        private static readonly FieldInfo? BaseInputPendingModeField = AccessTools.Field(typeof(BaseInputManager), "_pendingInputMode");
        private static readonly FieldInfo? DreamWorldClosingEyesField = AccessTools.Field(typeof(DreamWorldController), "_closingEyes");
        private static readonly FieldInfo? DreamWorldExitTimeField = AccessTools.Field(typeof(DreamWorldController), "_exitDreamTime");
        private static readonly MethodInfo? DreamWorldFixedUpdateMethod = AccessTools.Method(typeof(DreamWorldController), "FixedUpdate");
        private static readonly FieldInfo? AlignDiscreteRotField = AccessTools.Field(typeof(AlignPlayerWithForce), "_updateDiscreteRotation");
        private static readonly FieldInfo? AlignWaitField = AccessTools.Field(typeof(AlignPlayerWithForce), "_waitForAlignment");
        private static readonly FieldInfo? FluidDetectorOwRbField = AccessTools.Field(typeof(FluidDetector), "_owRigidbody");
        private static readonly FieldInfo? HighSpeedSensorIsPlayerField = AccessTools.Field(typeof(HighSpeedImpactSensor), "_isPlayer");
        private static readonly FieldInfo? HighSpeedSensorDieNextUpdateField = AccessTools.Field(typeof(HighSpeedImpactSensor), "_dieNextUpdate");
        private static readonly FieldInfo? InputManagerFadeFractionField = AccessTools.Field(typeof(InputManager), "_inputFadeFraction");
        private static readonly FieldInfo? CursorManagerPausedField = AccessTools.Field(typeof(CursorManager), "_isPaused");
        private static readonly MethodInfo? CursorManagerRefreshMethod = AccessTools.Method(typeof(CursorManager), "RefreshCursorState");
        private static readonly MethodInfo? PlayerCtrlDisableZeroGMethod = AccessTools.Method(typeof(PlayerCharacterController), "DisableZeroGMovement");
        private static readonly MethodInfo? PlayerCtrlEnableZeroGMethod = AccessTools.Method(typeof(PlayerCharacterController), "EnableZeroGMovement");
        private static readonly MethodInfo? PlayerCamStopSnappingMethod = AccessTools.Method(typeof(PlayerCameraController), "StopSnapping");
        private static readonly MethodInfo? AlignPlayerForceCheckMethod = AccessTools.Method(typeof(AlignPlayerWithForce), "CheckAlignmentRequirements");
        private static readonly MethodInfo? AlignPlayerForceInitMethod = AccessTools.Method(typeof(AlignPlayerWithForce), "InitAlignment");

        private static readonly FieldInfo? DeathMgrIsDyingField = AccessTools.Field(typeof(DeathManager), "_isDying");
        private static readonly FieldInfo? DeathMgrIsDeadField = AccessTools.Field(typeof(DeathManager), "_isDead");
        private static readonly FieldInfo? DeathMgrDeathTypeField = AccessTools.Field(typeof(DeathManager), "_deathType");
        private static readonly FieldInfo? DeathMgrResurrectDelayField = AccessTools.Field(typeof(DeathManager), "_resurrectAfterDelay");
        private static readonly MethodInfo? DeathMgrCheckDreamWakeMethod = AccessTools.Method(typeof(DeathManager), "CheckShouldWakeInDreamWorld");
        private static readonly MethodInfo? CamEffectResetDeathMethod = AccessTools.Method(typeof(PlayerCameraEffectController), "ResetDeathSequence");
        private static readonly FieldInfo? PlayerStateIsDeadField = AccessTools.Field(typeof(PlayerState), "_isDead");
        private static readonly FieldInfo? PauseListenerLockCountField = AccessTools.Field(typeof(PauseCommandListener), "_pauseCommandLockCount");
        private static readonly FieldInfo? VisorCrackedField = AccessTools.Field(typeof(VisorEffectController), "_cracked");
        private static readonly FieldInfo? VisorCrackRendererField = AccessTools.Field(typeof(VisorEffectController), "_crackEffectRenderer");
        private static readonly FieldInfo? SuitContainsField = AccessTools.Field(typeof(SuitPickupVolume), "_containsSuit");
        private static readonly FieldInfo? SuitGeometryField = AccessTools.Field(typeof(SuitPickupVolume), "_suitGeometry");
        private static readonly FieldInfo? SuitToolGeometryField = AccessTools.Field(typeof(SuitPickupVolume), "_toolGeometry");
        private static readonly FieldInfo? SuitOwColliderField = AccessTools.Field(typeof(SuitPickupVolume), "_suitOWCollider");
        private static readonly FieldInfo? SuitInteractVolField = AccessTools.Field(typeof(SuitPickupVolume), "_interactVolume");
        private static readonly FieldInfo? SuitPickupCmdIdxField = AccessTools.Field(typeof(SuitPickupVolume), "_pickupSuitCommandIndex");

        private static readonly FieldInfo? GhostBrainControllerField = AccessTools.Field(typeof(GhostBrain), "_controller");
        private static readonly FieldInfo? GhostBrainDataField = AccessTools.Field(typeof(GhostBrain), "_data");
        private static readonly FieldInfo? GhostBrainEffectsField = AccessTools.Field(typeof(GhostBrain), "_effects");
        private static readonly FieldInfo? GhostBrainSensorsField = AccessTools.Field(typeof(GhostBrain), "_sensors");
        private static readonly MethodInfo? GhostBrainFixedUpdateThreatMethod = AccessTools.Method(typeof(GhostBrain), "FixedUpdate_ThreatAwareness");
        private static readonly FieldInfo? GhostControllerVelField = AccessTools.Field(typeof(GhostController), "_velocity");
        private static readonly FieldInfo? GhostControllerAngVelField = AccessTools.Field(typeof(GhostController), "_angularVelocity");
        private static readonly FieldInfo? GhostControllerNodeRootField = AccessTools.Field(typeof(GhostController), "_nodeRoot");
        private static readonly FieldInfo? GhostControllerLanternField = AccessTools.Field(typeof(GhostController), "_lantern");
        private static readonly FieldInfo? GhostControllerGrabField = AccessTools.Field(typeof(GhostController), "_grabController");
        private static readonly FieldInfo? GhostGrabPlayerAttachedField = AccessTools.Field(typeof(GhostGrabController), "_playerAttached");

        private static readonly List<NomaiInterfaceSlot> _subscribedSlots = new List<NomaiInterfaceSlot>();
        private static readonly List<AbstractGhostDoorInterface> _subscribedGhostDoors = new List<AbstractGhostDoorInterface>();

        // Shared Ship state
        private static PlayerAttachPoint? _sharedShipAttachPoint;
        private static bool _isBuckledToShip;
        private static ShipStatePacket? _remoteShipPacket;
        private static float _lastRemoteShipTime = -100f;
        private static float _lastShipForcePosTime = -100f;
        private static bool _shipForcesDisabled;
        private static InteractZone? _shipHatchInteractZone;
        private static HatchController? _shipHatchController;
        private static ShipTractorBeamSwitch? _shipTractorBeamSwitch;

        private static bool _harmonyApplied;
        private static bool _cachesBuilt;
        private static float _warpInvincibleTimer;
        private static float _shipInvincibleTimer;
        private static float _inputFadeRestoreTimer;
        private static bool _suppressBlowOutAudio;

        private const float RemoteRaftSyncTimeout = 1.8f;
        private static readonly Dictionary<int, float> _nativeSensorIlluminatedTime = new Dictionary<int, float>();
        private static readonly HashSet<int> _remotelyDrivenRaftBodies = new HashSet<int>();
        private static readonly Dictionary<int, float> _recentlySyncedRaftBodies = new Dictionary<int, float>();
        private static readonly HashSet<string> _localOwnedRaftPaths = new HashSet<string>();
        private static float _lastRemoteRaftCarryTime = -100f;

        public static uint LocalPlayerId { get; set; }
        public static bool SuppressNetworkSend { get; private set; }
        public static bool IsLocalSpectating { get; set; }
        public static bool IsSharedLoopRestarting { get; set; }
        public static bool IsRemotePlayerPilotingShip => _remoteShipPacket != null && (Time.unscaledTime - _lastRemoteShipTime < 1.2f);
        public static bool IsBuckledToSharedShip => _isBuckledToShip && _sharedShipAttachPoint != null && PlayerState.IsAttached();
        public static PlayerAttachPoint? SharedShipAttachPoint => _sharedShipAttachPoint;

        public static Func<DeathManager, bool>? ShouldInterceptSoloDeath;
        public static Action? OnSoloDeathIntercepted;
        public static event Action<string>? OnLocalFactRevealed;
        public static event Action<WorldObjectStatePacket>? OnLocalWorldObjectChanged;
        public static event Action<ItemSocketSyncPacket>? OnLocalItemSocketChanged;
        public static event Action? OnLocalLoopRestarted;

        public static void SuppressShipImpactDamage(float duration = 2.0f)
        {
            if (duration > _shipInvincibleTimer)
                _shipInvincibleTimer = duration;
        }

        public static void SetWarpInvincible(float seconds)
        {
            _warpInvincibleTimer = Mathf.Max(_warpInvincibleTimer, seconds);
        }

        public static void TickWarpInvincible(float dt)
        {
            if (_warpInvincibleTimer > 0f)
            {
                _warpInvincibleTimer -= dt;
                if (_warpInvincibleTimer < 0f)
                    _warpInvincibleTimer = 0f;
            }
            if (_shipInvincibleTimer > 0f)
            {
                _shipInvincibleTimer -= dt;
                if (_shipInvincibleTimer < 0f)
                    _shipInvincibleTimer = 0f;
            }

            if (_inputFadeRestoreTimer > 0f)
            {
                _inputFadeRestoreTimer -= Time.unscaledDeltaTime;
                if (_inputFadeRestoreTimer < 0f)
                    _inputFadeRestoreTimer = 0f;

                if (!PlayerState.IsSleepingAtCampfire() && !PlayerState.IsSleepingAtDreamCampfire())
                {
                    if (OWInput.SharedInputManager is InputManager im)
                        InputManagerFadeFractionField?.SetValue(im, 1f);

                    if (!IsBuckledToSharedShip && PlayerState.InZeroG())
                    {
                        var alignForce = Locator.GetPlayerTransform()?.GetComponent<AlignPlayerWithForce>();
                        if (alignForce != null && AlignPlayerForceCheckMethod != null && (bool)AlignPlayerForceCheckMethod.Invoke(alignForce, null))
                        {
                            AlignPlayerForceInitMethod?.Invoke(alignForce, null);
                            PlayerStateAlignedWithField?.SetValue(null, true);
                            var pcc = Locator.GetPlayerController();
                            if (pcc != null)
                            {
                                PlayerCtrlDisableZeroGMethod?.Invoke(pcc, null);
                                PlayerCtrlAlignedToForceField?.SetValue(pcc, true);
                            }
                        }
                    }
                }
            }
        }

        public static void EnsureShipUnsuspended(OWRigidbody? shipBody)
        {
            if (shipBody == null || !shipBody.IsSuspended())
                return;
            SuppressShipImpactDamage(2.0f);
            try
            {
                OWRigidbodyUnsuspendImmediateMethod?.Invoke(shipBody, new object[] { false });
            }
            catch { }
        }

        public static bool CheckShouldWakeInDreamWorld(DeathManager? dm)
        {
            if (dm == null || DeathMgrCheckDreamWakeMethod == null)
                return false;
            try
            {
                return (bool)DeathMgrCheckDreamWakeMethod.Invoke(dm, null);
            }
            catch
            {
                return false;
            }
        }

        public static void PrepareSpectatorState()
        {
            IsLocalSpectating = true;
            try
            {
                DeathManager? dm = Object.FindObjectOfType<DeathManager>();
                if (dm != null)
                {
                    DeathMgrIsDyingField?.SetValue(dm, false);
                    DeathMgrIsDeadField?.SetValue(dm, false);
                    dm.enabled = false;
                }

                var pauseListener = Locator.GetPauseCommandListener();
                if (pauseListener != null)
                {
                    PauseListenerLockCountField?.SetValue(pauseListener, 0);
                    pauseListener.enabled = true;
                }

                AudioListener.volume = 1f;

                OWCamera? playerCam = Locator.GetPlayerCamera();
                if (playerCam != null)
                {
                    var fx = playerCam.GetComponent<PlayerCameraEffectController>();
                    if (fx != null)
                    {
                        try { CamEffectResetDeathMethod?.Invoke(fx, null); } catch { }
                        fx.OpenEyes(0.15f, true);
                    }
                    if (playerCam.mainCamera != null)
                        playerCam.mainCamera.enabled = false;
                }
            }
            catch { }
        }

        public static void ResetLocalDeathStateForRestart()
        {
            IsLocalSpectating = false;
            try
            {
                DeathManager? dm = Object.FindObjectOfType<DeathManager>();
                if (dm != null)
                {
                    DeathMgrIsDyingField?.SetValue(dm, false);
                    DeathMgrIsDeadField?.SetValue(dm, false);
                    DeathMgrDeathTypeField?.SetValue(dm, DeathType.Default);
                    DeathMgrResurrectDelayField?.SetValue(dm, false);
                    dm.enabled = false;
                }
                PlayerStateIsDeadField?.SetValue(null, false);

                var pauseListener = Locator.GetPauseCommandListener();
                if (pauseListener != null)
                {
                    PauseListenerLockCountField?.SetValue(pauseListener, 0);
                    pauseListener.enabled = true;
                }

                AudioListener.volume = 1f;
            }
            catch { }
        }

        public static bool ResetLocalDeathAndRespawnInShip(Vector3 shipFallbackWorldPos, Quaternion shipFallbackWorldRot)
        {
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (playerBody == null)
                return false;

            IsLocalSpectating = false;
            SuppressShipImpactDamage(3.0f);
            SetWarpInvincible(3.0f);

            try
            {
                DeathManager? dm = Object.FindObjectOfType<DeathManager>();
                if (dm != null)
                {
                    DeathMgrIsDyingField?.SetValue(dm, false);
                    DeathMgrIsDeadField?.SetValue(dm, false);
                    DeathMgrDeathTypeField?.SetValue(dm, DeathType.Default);
                    DeathMgrResurrectDelayField?.SetValue(dm, false);
                    dm.enabled = false;
                }

                PlayerStateIsDeadField?.SetValue(null, false);

                var pauseListener = Locator.GetPauseCommandListener();
                if (pauseListener != null)
                {
                    PauseListenerLockCountField?.SetValue(pauseListener, 0);
                    pauseListener.enabled = true;
                }

                AudioListener.volume = 1f;

                HUDCanvas? hud = Object.FindObjectOfType<HUDCanvas>();
                if (hud != null)
                    hud.enabled = true;

                VisorEffectController? visor = Object.FindObjectOfType<VisorEffectController>();
                if (visor != null)
                {
                    VisorCrackedField?.SetValue(visor, false);
                    if (VisorCrackRendererField?.GetValue(visor) is Renderer crackRend)
                        crackRend.enabled = false;
                }

                OWCamera? playerCam = Locator.GetPlayerCamera();
                if (playerCam != null)
                {
                    var fx = playerCam.GetComponent<PlayerCameraEffectController>();
                    if (fx != null)
                    {
                        try { CamEffectResetDeathMethod?.Invoke(fx, null); } catch { }
                        fx.OpenEyes(0.45f, true);
                    }
                }

                GlobalMessenger.FireEvent("PlayerResurrection");

                var pcc = Locator.GetPlayerController();
                if (pcc != null)
                    pcc.enabled = true;
                var alignForce = Locator.GetPlayerTransform()?.GetComponent<AlignPlayerWithForce>();
                if (alignForce != null)
                    alignForce.enabled = true;
                playerBody.FreezeRotation();
                Locator.GetPromptManager()?.SetPromptsVisible(true);

                var resources = playerBody.GetComponent<PlayerResources>() ?? Locator.GetPlayerTransform()?.GetComponent<PlayerResources>();
                resources?.DebugRefillResources();

                // Teleport inside the shared ship cabin
                OWRigidbody? shipBody = Locator.GetShipBody();
                Transform? shipTf = Locator.GetShipTransform();
                if (shipBody != null && shipTf != null)
                {
                    EnsureShipUnsuspended(shipBody);
                    if (shipFallbackWorldPos.sqrMagnitude > 0.01f &&
                        (shipBody.GetPosition() - shipFallbackWorldPos).sqrMagnitude > 64f &&
                        !IsRemotePlayerPilotingShip)
                    {
                        shipBody.SetPosition(shipFallbackWorldPos);
                        shipBody.SetRotation(shipFallbackWorldRot);
                        Physics.SyncTransforms();
                    }

                    Vector3 cabinPos = shipTf.TransformPoint(new Vector3(0f, 0.85f, -1.25f));
                    Quaternion cabinRot = shipTf.rotation;
                    playerBody.SetPosition(cabinPos);
                    playerBody.SetRotation(cabinRot);
                    playerBody.SetVelocity(shipBody.GetPointVelocity(cabinPos));
                    Physics.SyncTransforms();

                    RestoreShipSuitAvailable(shipTf);
                }

                EnsureGameplayInputAndCameraReady(true);
                return true;
            }
            catch
            {
                EnsureGameplayInputAndCameraReady(true);
                return false;
            }
        }

        private static void RestoreShipSuitAvailable(Transform shipTf)
        {
            try
            {
                PlayerSpacesuit? suit = Locator.GetPlayerSuit();
                if (suit != null && suit.IsWearingSuit(false))
                    suit.RemoveSuit(true);

                foreach (var spv in shipTf.GetComponentsInChildren<SuitPickupVolume>(true))
                {
                    if (spv == null) continue;
                    SuitContainsField?.SetValue(spv, true);
                    if (SuitGeometryField?.GetValue(spv) is GameObject suitGeo)
                        suitGeo.SetActive(true);
                    if (SuitToolGeometryField?.GetValue(spv) is GameObject[] tools)
                    {
                        for (int i = 0; i < tools.Length; i++)
                            tools[i]?.SetActive(true);
                    }
                    if (SuitOwColliderField?.GetValue(spv) is OWCollider owc)
                        owc.SetActivation(true);
                    if (SuitInteractVolField?.GetValue(spv) is MultipleInteractionVolume miv)
                    {
                        int cmdIdx = SuitPickupCmdIdxField != null ? (int)SuitPickupCmdIdxField.GetValue(spv) : 0;
                        miv.ChangePrompt((UITextType)275, cmdIdx);
                        miv.EnableSingleInteraction(true, cmdIdx);
                        miv.ResetInteraction();
                    }
                }
            }
            catch { }
        }

        public static void EnsureHarmonyPatched()
        {
            if (_harmonyApplied)
                return;

            var harmony = new Harmony("OWDirectMP.SharedWorld");
            harmony.PatchAll(typeof(SharedWorldManager).Assembly);
            MultiplayerSaveManager.Initialize(harmony);
            ItemsAndSocketsSync.Initialize(harmony);
            ShipSystemsAndDamageSync.Initialize(harmony);
            HandheldToolsSync.Initialize(harmony);
            HazardsSyncModule.Initialize(harmony);
            QuantumSyncModule.Initialize(harmony);
            DreamWorldAndEyeModule.Initialize(harmony);
            _harmonyApplied = true;
        }

        public static void RunSuppressed(Action action)
        {
            bool prev = SuppressNetworkSend;
            SuppressNetworkSend = true;
            try
            {
                action();
            }
            finally
            {
                SuppressNetworkSend = prev;
            }
        }

        public static void ClearLoopState()
        {
            _knownWorldStates.Clear();
            _knownSocketStates.Clear();
            _remoteRaftStates.Clear();
            _remoteGhostStates.Clear();
            _recentRemoteApplyTimes.Clear();
            _recentLocalSendTimes.Clear();
            _localOwnedRaftPaths.Clear();
            _recentlySyncedRaftBodies.Clear();
            _remotelyDrivenRaftBodies.Clear();
            _lastRemoteRaftCarryTime = -100f;
            _remoteShipPacket = null;
            _lastRemoteShipTime = -100f;
            _shipForcesDisabled = false;
            _isBuckledToShip = false;
            _sharedShipAttachPoint = null;
            _shipInvincibleTimer = 0f;
            IsLocalSpectating = false;
            IsSharedLoopRestarting = false;
            RemotePlayerProxy.ClearLightPresets();
        }

        public static PlayerAttachPoint? EnsureSharedShipAttachPoint()
        {
            Transform? shipTf = Locator.GetShipTransform();
            if (shipTf == null)
                return null;

            if (_sharedShipAttachPoint != null && _sharedShipAttachPoint.transform.parent == shipTf)
                return _sharedShipAttachPoint;

            Transform? existing = shipTf.Find("OWDirectMP_PassengerBuckle");
            GameObject buckleGo = existing != null ? existing.gameObject : new GameObject("OWDirectMP_PassengerBuckle");
            if (existing == null)
            {
                buckleGo.transform.SetParent(shipTf, false);
                buckleGo.transform.localPosition = new Vector3(0f, 0.85f, -1.25f);
                buckleGo.transform.localRotation = Quaternion.identity;
            }
            buckleGo.SetActive(true);

            var attach = buckleGo.GetComponent<PlayerAttachPoint>() ?? buckleGo.AddComponent<PlayerAttachPoint>();
            AttachLockTurningField?.SetValue(attach, false);
            // _matchRotation = true overwrites _playerTransform.localRotation to identity every FixedUpdate,
            // locking horizontal look straight ahead. Parenting to shipTf already rotates the player with the ship.
            AttachMatchRotField?.SetValue(attach, false);
            AttachCenterCameraField?.SetValue(attach, false);

            // Populate references immediately in case Awake/Start hasn't ticked yet
            if (AttachPlayerTfField?.GetValue(attach) == null)
                AttachPlayerTfField?.SetValue(attach, Locator.GetPlayerTransform());
            if (AttachPlayerBodyField?.GetValue(attach) == null)
                AttachPlayerBodyField?.SetValue(attach, Locator.GetPlayerBody());
            if (AttachPlayerCtrlField?.GetValue(attach) == null)
                AttachPlayerCtrlField?.SetValue(attach, Locator.GetPlayerController());
            if (AttachFpsCamField?.GetValue(attach) == null)
                AttachFpsCamField?.SetValue(attach, Locator.GetPlayerCameraController());

            _sharedShipAttachPoint = attach;
            return attach;
        }

        public static InputMode GetPendingInputMode()
        {
            try
            {
                InputMode[] stack = OWInput.GetInputModeStack();
                if (stack != null && stack.Length > 0)
                    return stack[0];
            }
            catch { }
            return OWInput.GetInputMode();
        }

        public static void SyncCurrentInputModeWithPending()
        {
            try
            {
                if (BaseInputPendingModeField != null && BaseInputCurrentModeField != null)
                {
                    BaseInputCurrentModeField.SetValue(null, BaseInputPendingModeField.GetValue(null));
                }
            }
            catch { }
        }

        public static void CompleteDreamExitImmediately(DreamWorldController? dwc)
        {
            if (dwc == null || !PlayerState.InDreamWorld())
                return;

            try
            {
                dwc.ExitDreamWorld(DreamWakeType.CampfireExtinguished);
                DreamWorldClosingEyesField?.SetValue(dwc, true);
                DreamWorldExitTimeField?.SetValue(dwc, Time.time - 1f);
                DreamWorldFixedUpdateMethod?.Invoke(dwc, null);
                ReticleController.Show();
                Locator.GetPromptManager()?.SetPromptsVisible(true);
            }
            catch { }
        }

        public static void EnsureGameplayInputAndCameraReady(bool restoreCharacterMovement)
        {
            try
            {
                var pcc = Locator.GetPlayerController();
                if (pcc != null)
                {
                    PlayerCtrlTurningLockedField?.SetValue(pcc, false);
                    PlayerCtrlTumblingField?.SetValue(pcc, false);
                    PlayerCtrlStaggeredField?.SetValue(pcc, false);
                    var alignForce = pcc.GetComponent<AlignPlayerWithForce>() ?? Locator.GetPlayerTransform()?.GetComponentInChildren<AlignPlayerWithForce>();
                    if (alignForce != null)
                    {
                        AlignDiscreteRotField?.SetValue(alignForce, false);
                        AlignWaitField?.SetValue(alignForce, false);
                    }

                    if (restoreCharacterMovement)
                    {
                        PlayerCtrlMovementLockedField?.SetValue(pcc, false);
                        pcc.UnlockMovement();
                        pcc.SetColliderActivation(true);

                        var destAlignForce = Locator.GetPlayerTransform()?.GetComponent<AlignPlayerWithForce>();
                        bool canAlignAtDest = !PlayerState.InZeroG() || PlayerState.IsInsideShip() ||
                            (destAlignForce != null && AlignPlayerForceCheckMethod != null && (bool)AlignPlayerForceCheckMethod.Invoke(destAlignForce, null));

                        if (canAlignAtDest)
                        {
                            if (destAlignForce != null)
                            {
                                AlignDiscreteRotField?.SetValue(destAlignForce, false);
                                AlignWaitField?.SetValue(destAlignForce, false);
                                if (PlayerState.InZeroG())
                                    AlignPlayerForceInitMethod?.Invoke(destAlignForce, null);
                            }
                            PlayerStateAlignedWithField?.SetValue(null, true);
                            PlayerCtrlDisableZeroGMethod?.Invoke(pcc, null);
                            PlayerCtrlAlignedToForceField?.SetValue(pcc, true);
                        }
                        else if (PlayerState.IsWearingSuit())
                        {
                            // Vanilla PlayerCharacterController.OnBreakPlayerForceAlignment never enables ZeroGMovement
                            // while wearing a suit (suit uses JetpackThrusterController); keeping it off avoids stuck look/motion.
                            PlayerCtrlDisableZeroGMethod?.Invoke(pcc, null);
                            PlayerCtrlAlignedToForceField?.SetValue(pcc, false);
                        }
                        else
                        {
                            PlayerCtrlEnableZeroGMethod?.Invoke(pcc, null);
                            PlayerCtrlAlignedToForceField?.SetValue(pcc, false);
                        }
                    }
                    else if (_isBuckledToShip && PlayerState.IsAttached())
                    {
                        // While buckled inside the shared ship cabin, prevent Zero-G + Suit checks in
                        // PlayerCameraController.UpdateInput and PlayerCharacterController.FixedUpdate from freezing look.
                        PlayerCtrlDisableZeroGMethod?.Invoke(pcc, null);
                        PlayerStateAlignedWithField?.SetValue(null, true);
                        PlayerCtrlAlignedToForceField?.SetValue(pcc, true);
                    }
                }

                if (restoreCharacterMovement)
                {
                    PlayerStateUsingShipCompField?.SetValue(null, false);
                    PlayerStateMapViewField?.SetValue(null, false);
                    PlayerStateInLandingViewField?.SetValue(null, false);
                    PlayerStateInConvField?.SetValue(null, false);
                    PlayerStateCamLockedField?.SetValue(null, false);
                    PlayerStateSleepingCampfireField?.SetValue(null, false);
                    PlayerStateSleepingDreamField?.SetValue(null, false);
                    PlayerStateFastForwardingField?.SetValue(null, false);
                    PlayerStateViewingProjectorField?.SetValue(null, false);

                    if (OWTime.IsPaused(OWTime.PauseType.Reading))
                        OWTime.Unpause(OWTime.PauseType.Reading);
                    if (OWTime.IsPaused(OWTime.PauseType.Sleeping))
                        OWTime.Unpause(OWTime.PauseType.Sleeping);
                    var pauseMenu = UnityEngine.Object.FindObjectOfType<PauseMenuManager>();
                    if (pauseMenu == null || !pauseMenu.IsOpen())
                    {
                        if (OWTime.IsPaused(OWTime.PauseType.Menu))
                            OWTime.Unpause(OWTime.PauseType.Menu);
                        var cursorMgr = UnityEngine.Object.FindObjectOfType<CursorManager>();
                        if (cursorMgr != null)
                            CursorManagerPausedField?.SetValue(cursorMgr, false);
                    }
                    if (Mathf.Abs(OWTime.GetTimeScale() - 1f) > 0.01f)
                        OWTime.SetTimeScale(1f);
                }

                if (OWInput.SharedInputManager is InputManager inputMgr)
                    InputManagerFadeFractionField?.SetValue(inputMgr, 1f);
                _inputFadeRestoreTimer = 0.8f;

                var camCtrl = Locator.GetPlayerCameraController();
                if (camCtrl != null)
                {
                    PlayerCamSnappingField?.SetValue(camCtrl, false);
                    PlayerCamLockedOnField?.SetValue(camCtrl, false);
                    PlayerCamStopSnappingMethod?.Invoke(camCtrl, null);
                    camCtrl.BreakLock();
                    if (restoreCharacterMovement)
                        camCtrl.ResetTargetFieldOfView();
                }

                if (restoreCharacterMovement)
                {
                    var lockOn = UnityEngine.Object.FindObjectOfType<PlayerLockOnTargeting>();
                    if (lockOn != null)
                        lockOn.BreakLock();
                }

                if (!PlayerState.AtFlightConsole())
                {
                    // BaseInputManager._currentInputMode lags _pendingInputMode by 1 frame; pop stale modal/UI frames cleanly.
                    for (int i = 0; i < 16; i++)
                    {
                        InputMode pending = GetPendingInputMode();
                        if (pending == InputMode.KeyboardInput || pending == InputMode.Menu ||
                            pending == InputMode.Rebinding || pending == InputMode.None ||
                            pending == InputMode.ShipComputer || pending == InputMode.Roasting ||
                            pending == InputMode.Map || pending == InputMode.Dialogue ||
                            pending == InputMode.LandingCam || pending == InputMode.ModelShip ||
                            pending == InputMode.SatelliteCam || pending == InputMode.StationaryProbeLauncher ||
                            pending == InputMode.NomaiRemoteCam || pending == InputMode.PatchingSuit ||
                            pending == InputMode.ShipCockpit)
                        {
                            OWInput.RestorePreviousInputs();
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (GetPendingInputMode() != InputMode.Character)
                    {
                        OWInput.ChangeInputMode(InputMode.Character);
                    }
                }

                SyncCurrentInputModeWithPending();
                InputMode activeMode = GetPendingInputMode();
                if (activeMode == InputMode.Character || activeMode == InputMode.ShipCockpit)
                {
                    if (UnityEngine.EventSystems.EventSystem.current != null)
                        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    var cursorMgr = UnityEngine.Object.FindObjectOfType<CursorManager>();
                    if (cursorMgr != null)
                        CursorManagerRefreshMethod?.Invoke(cursorMgr, null);
                }
            }
            catch { }
        }

        public static void UnbuckleFromSharedShip()
        {
            SetWarpInvincible(1.5f);
            try
            {
                if (_sharedShipAttachPoint != null && _sharedShipAttachPoint.enabled)
                {
                    _sharedShipAttachPoint.DetachPlayer();
                }
                else
                {
                    Transform? playerTf = Locator.GetPlayerTransform();
                    if (playerTf != null && _sharedShipAttachPoint != null && playerTf.parent == _sharedShipAttachPoint.transform)
                        playerTf.SetParent(null);
                    Locator.GetPlayerBody()?.MakeNonKinematic();
                    PlayerStateAttachedField?.SetValue(null, false);
                }

                OWRigidbody? shipBody = Locator.GetShipBody();
                OWRigidbody? playerBody = Locator.GetPlayerBody();
                if (shipBody != null && playerBody != null)
                {
                    playerBody.SetVelocity(shipBody.GetPointVelocity(playerBody.GetPosition()));
                    Physics.SyncTransforms();
                }
            }
            catch { }
            _isBuckledToShip = false;
            EnsureGameplayInputAndCameraReady(restoreCharacterMovement: true);
        }

        public static bool ToggleSharedShipBuckle(bool warpInsideCabin = false)
        {
            if (IsBuckledToSharedShip)
            {
                UnbuckleFromSharedShip();
                return false;
            }

            var attach = EnsureSharedShipAttachPoint();
            Transform? shipTf = Locator.GetShipTransform();
            OWRigidbody? shipBody = Locator.GetShipBody();
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (attach == null || shipTf == null || shipBody == null || playerBody == null)
                return false;

            SetWarpInvincible(3.0f);

            // Re-ensure PlayerAttachPoint references before AttachPlayer()
            AttachLockTurningField?.SetValue(attach, false);
            AttachMatchRotField?.SetValue(attach, false);
            AttachCenterCameraField?.SetValue(attach, false);
            if (AttachPlayerTfField?.GetValue(attach) == null)
                AttachPlayerTfField?.SetValue(attach, Locator.GetPlayerTransform());
            if (AttachPlayerBodyField?.GetValue(attach) == null)
                AttachPlayerBodyField?.SetValue(attach, playerBody);
            if (AttachPlayerCtrlField?.GetValue(attach) == null)
                AttachPlayerCtrlField?.SetValue(attach, Locator.GetPlayerController());
            if (AttachFpsCamField?.GetValue(attach) == null)
                AttachFpsCamField?.SetValue(attach, Locator.GetPlayerCameraController());

            if (warpInsideCabin || !PlayerState.IsInsideShip())
            {
                attach.transform.localPosition = new Vector3(0f, 0.85f, -1.25f);
                attach.transform.localRotation = Quaternion.identity;

                playerBody.SetPosition(attach.transform.position);
                playerBody.SetRotation(shipTf.rotation);
                playerBody.SetVelocity(shipBody.GetPointVelocity(attach.transform.position));
                Physics.SyncTransforms();

                typeof(PlayerState).GetField("_insideShip", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, true);
            }
            else
            {
                // Buckle directly at the spot on the ship floor where the player is standing
                attach.transform.position = playerBody.GetPosition();
                attach.transform.rotation = shipTf.rotation;
            }

            EnsureGameplayInputAndCameraReady(restoreCharacterMovement: true);
            attach.AttachPlayer();
            _isBuckledToShip = true;
            // Ensure Start() or AttachPlayer()'s LockMovement cannot lock camera turning or input mode
            EnsureGameplayInputAndCameraReady(restoreCharacterMovement: false);
            return true;
        }

        public static void ApplySharedShipState(ShipStatePacket pkt)
        {
            if (pkt == null || PlayerState.AtFlightConsole())
                return;

            if (_remoteShipPacket == null || (Time.unscaledTime - _lastRemoteShipTime) > 0.65f)
                SuppressShipImpactDamage(2.0f);

            _remoteShipPacket = pkt;
            _lastRemoteShipTime = Time.unscaledTime;
        }

        private static void SetShipForcesEnabled(OWRigidbody shipBody, bool enabled)
        {
            var forceApplier = shipBody.GetComponent<ForceApplier>();
            if (forceApplier != null)
            {
                if (forceApplier.GetApplyForces() != enabled)
                    forceApplier.SetApplyForces(enabled);
                if (forceApplier.GetApplyFluids() != enabled)
                    forceApplier.SetApplyFluids(enabled);
            }
            _shipForcesDisabled = !enabled;
        }

        public static void UpdateSharedShip(float dt)
        {
            if (_isBuckledToShip && !PlayerState.IsAttached())
                _isBuckledToShip = false;

            if (_isBuckledToShip && _sharedShipAttachPoint != null)
            {
                AttachMatchRotField?.SetValue(_sharedShipAttachPoint, false);
                PlayerStateAlignedWithField?.SetValue(null, true);
                var pcc = Locator.GetPlayerController();
                if (pcc != null)
                {
                    PlayerCtrlAlignedToForceField?.SetValue(pcc, true);
                    PlayerCtrlTurningLockedField?.SetValue(pcc, false);
                }
            }

            OWRigidbody? shipBody = Locator.GetShipBody();
            if (!IsRemotePlayerPilotingShip || _remoteShipPacket == null || PlayerState.AtFlightConsole())
            {
                if (_shipForcesDisabled && shipBody != null)
                    SetShipForcesEnabled(shipBody, true);
                return;
            }

            if (shipBody == null)
                return;

            AstroObject? refBody = AstroSyncHelper.ResolveReference(_remoteShipPacket.RefBodyId);
            if (refBody == null)
                return;

            Vector3 lp = new Vector3(_remoteShipPacket.Position.X, _remoteShipPacket.Position.Y, _remoteShipPacket.Position.Z);
            Quaternion lr = new Quaternion(_remoteShipPacket.Rotation.X, _remoteShipPacket.Rotation.Y, _remoteShipPacket.Rotation.Z, _remoteShipPacket.Rotation.W);
            if (lr.x == 0f && lr.y == 0f && lr.z == 0f && lr.w == 0f)
                lr = Quaternion.identity;
            Vector3 lv = new Vector3(_remoteShipPacket.Velocity.X, _remoteShipPacket.Velocity.Y, _remoteShipPacket.Velocity.Z);

            float ts = Time.timeScale <= 0.001f ? 0f : Mathf.Max(Time.timeScale, 0f);
            float age = Mathf.Clamp(Time.unscaledTime - _lastRemoteShipTime, 0f, 0.12f) * ts;
            Vector3 extrapolatedLocalPos = lp + lv * age;

            if (!AstroSyncHelper.TryToWorld(_remoteShipPacket.RefBodyId, extrapolatedLocalPos, lr, out Vector3 targetPos, out Quaternion worldRot))
                return;

            Vector3 worldVel = AstroSyncHelper.ToWorldVelocityAtPoint(refBody, lv, targetPos);
            Vector3 localAngVel = new Vector3(_remoteShipPacket.AngularVelocity.X, _remoteShipPacket.AngularVelocity.Y, _remoteShipPacket.AngularVelocity.Z);
            OWRigidbody? anchorOwRb = refBody.GetOWRigidbody();
            Vector3 anchorAngVel = anchorOwRb != null ? anchorOwRb.GetAngularVelocity() : Vector3.zero;
            Vector3 worldAngVel = anchorAngVel + worldRot * localAngVel;

            Vector3 prevPos = shipBody.GetPosition();
            Quaternion prevRot = shipBody.GetRotation();
            Vector3 posErr = targetPos - prevPos;
            float distSq = posErr.sqrMagnitude;
            float angleDiff = Quaternion.Angle(prevRot, worldRot);
            if (distSq > 225f || angleDiff > 15f)
                SuppressShipImpactDamage(2.0f);

            bool anyRemotePiloting = false;
            var proxies = RemotePlayerProxy.ActiveProxies;
            for (int i = 0; i < proxies.Count; i++)
            {
                if (proxies[i] != null && proxies[i].IsAtFlightConsole)
                {
                    anyRemotePiloting = true;
                    break;
                }
            }

            // When nobody is piloting and the ship is stationary/parked at virtually the exact same spot, let local physics hold it still
            if (!anyRemotePiloting && lv.sqrMagnitude < 0.1f && distSq < 0.25f && angleDiff < 2.5f)
            {
                if (_shipForcesDisabled)
                    SetShipForcesEnabled(shipBody, true);
                return;
            }

            if (!_shipForcesDisabled)
                SetShipForcesEnabled(shipBody, false);

            if (shipBody.IsSuspended())
                shipBody.Unsuspend();

            // If remote ship is inside The Stranger (RingWorld), keep RingWorld cloak & sector volumes updated on passenger/ship
            if (_remoteShipPacket.RefBodyId == (int)AstroObject.Name.RingWorld && refBody != null)
            {
                EnsureRingWorldDetectorsEntered(refBody, shipBody, targetPos);
            }

            OWRigidbody? playerBody = Locator.GetPlayerBody();
            bool shouldMovePlayer = IsBuckledToSharedShip || PlayerState.IsInsideShip();
            if (!shouldMovePlayer && playerBody != null && !PlayerState.IsAttached())
            {
                Vector3 shipLocal = shipBody.transform.InverseTransformPoint(playerBody.GetPosition());
                shouldMovePlayer = Mathf.Abs(shipLocal.x) < 2.2f && Mathf.Abs(shipLocal.y) < 2.2f && shipLocal.z > -3.2f && shipLocal.z < 2.6f;
            }

            bool forceRepositionNow = distSq > 25f || angleDiff > 25f;
            if (!forceRepositionNow && (!shouldMovePlayer || (Time.unscaledTime - _lastShipForcePosTime >= 1.0f && (distSq > 0.04f || angleDiff > 1.5f))))
            {
                forceRepositionNow = !shouldMovePlayer ? (distSq > 0.25f || angleDiff > 5f) : true;
            }

            if (forceRepositionNow)
            {
                _lastShipForcePosTime = Time.unscaledTime;

                if (shouldMovePlayer && playerBody != null && !PlayerState.IsAttached())
                {
                    Vector3 relPos = shipBody.transform.InverseTransformPoint(playerBody.GetPosition());
                    Quaternion relRot = Quaternion.Inverse(shipBody.transform.rotation) * playerBody.GetRotation();
                    Vector3 relVel = playerBody.GetVelocity() - shipBody.GetVelocity();

                    shipBody.transform.position = targetPos;
                    shipBody.transform.rotation = worldRot;

                    playerBody.SetPosition(shipBody.transform.TransformPoint(relPos));
                    playerBody.SetRotation(shipBody.transform.rotation * relRot);
                    playerBody.SetVelocity(worldVel + relVel);
                    Physics.SyncTransforms();
                }
                else
                {
                    shipBody.transform.position = targetPos;
                    shipBody.transform.rotation = worldRot;
                    if (shouldMovePlayer && PlayerState.IsAttached())
                    {
                        if (playerBody != null)
                            playerBody.SetVelocity(worldVel);
                        Physics.SyncTransforms();
                        GlobalMessenger.FireEvent("PlayerRepositioned");
                    }
                    else
                    {
                        Physics.SyncTransforms();
                    }
                }
            }

            // Smooth velocity + angular velocity tracking (prevents buckled passenger jitter, fallouts, and high-speed impact deaths)
            float followTau = Mathf.Max(dt * 8f, 0.16f);
            Vector3 velCorrection = Vector3.ClampMagnitude(posErr / followTau, 12f);
            shipBody.SetVelocity(worldVel + velCorrection);

            Quaternion deltaRot = worldRot * Quaternion.Inverse(shipBody.transform.rotation);
            deltaRot.ToAngleAxis(out float angleDeg, out Vector3 axis);
            if (angleDeg > 180f) angleDeg -= 360f;
            Vector3 angCorrection = Vector3.zero;
            if (axis.sqrMagnitude > 0.0001f && Mathf.Abs(angleDeg) > 0.05f)
            {
                float angSpeed = Mathf.Clamp(angleDeg * Mathf.Deg2Rad / followTau, -3.5f, 3.5f);
                angCorrection = axis.normalized * angSpeed;
            }
            Vector3 desiredShipAngVel = worldAngVel + angCorrection;
            shipBody.SetAngularVelocity(desiredShipAngVel);
            OWRigidbodyCurrentAngVelField?.SetValue(shipBody, desiredShipAngVel);
        }

        private static float _lastRingWorldCheckTime = -100f;
        private static void EnsureRingWorldDetectorsEntered(AstroObject rw, OWRigidbody shipBody, Vector3 shipPos)
        {
            if (Time.unscaledTime - _lastRingWorldCheckTime < 0.5f)
                return;
            _lastRingWorldCheckTime = Time.unscaledTime;

            try
            {
                GameObject? playerDet = Locator.GetPlayerDetector();
                GameObject? camDet = Locator.GetPlayerCameraDetector();
                GameObject? shipDet = Locator.GetShipDetector();

                OWTriggerVolume? rootVol = rw.GetRootSector()?.GetTriggerVolume();
                if (rootVol != null)
                {
                    if (playerDet != null) rootVol.AddObjectToVolume(playerDet);
                    if (camDet != null) rootVol.AddObjectToVolume(camDet);
                    if (shipDet != null) rootVol.AddObjectToVolume(shipDet);
                }

                float distSq = (rw.transform.position - shipPos).sqrMagnitude;
                if (distSq < 490000f) // within 700m (cloak sphere)
                {
                    CloakFieldController? cfc = Locator.GetCloakFieldController();
                    if (cfc != null)
                    {
                        var cloakVol = AccessTools.Field(typeof(CloakFieldController), "_cloakSphereVolume")?.GetValue(cfc) as OWTriggerVolume;
                        if (cloakVol != null)
                        {
                            if (playerDet != null) cloakVol.AddObjectToVolume(playerDet);
                            if (camDet != null) cloakVol.AddObjectToVolume(camDet);
                            if (shipDet != null) cloakVol.AddObjectToVolume(shipDet);
                        }
                    }

                    RingWorldController? rwc = Locator.GetRingWorldController();
                    if (rwc != null && !rwc.isPlayerInside && (IsBuckledToSharedShip || PlayerState.IsInsideShip()))
                    {
                        Vector3 localShip = rw.transform.InverseTransformPoint(shipPos);
                        if (Mathf.Abs(localShip.y) < 340f && (localShip.x * localShip.x + localShip.z * localShip.z) < 176400f)
                        {
                            var insideVol = AccessTools.Field(typeof(RingWorldController), "_insideRingWorldVolume")?.GetValue(rwc) as OWTriggerVolume;
                            if (insideVol != null)
                            {
                                if (playerDet != null) insideVol.AddObjectToVolume(playerDet);
                                if (camDet != null) insideVol.AddObjectToVolume(camDet);
                                if (shipDet != null) insideVol.AddObjectToVolume(shipDet);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public static void RebuildWorldCaches()
        {
            ClearCaches();

            foreach (var door in Resources.FindObjectsOfTypeAll<AbstractDoor>())
            {
                if (door != null && door.gameObject.scene.IsValid())
                    RegisterInCache(_doors, door.transform, door);
            }

            foreach (var slot in Resources.FindObjectsOfTypeAll<NomaiInterfaceSlot>())
            {
                if (slot != null && slot.gameObject.scene.IsValid())
                {
                    RegisterInCache(_slots, slot.transform, slot);
                    slot.OnSlotActivated += HandleSlotActivated;
                    slot.OnSlotDeactivated += HandleSlotDeactivated;
                    _subscribedSlots.Add(slot);
                }
            }

            foreach (var orb in Resources.FindObjectsOfTypeAll<NomaiInterfaceOrb>())
            {
                if (orb != null && orb.gameObject.scene.IsValid())
                    RegisterInCache(_orbs, orb.transform, orb);
            }

            foreach (var cf in Resources.FindObjectsOfTypeAll<Campfire>())
            {
                if (cf != null && cf.gameObject.scene.IsValid())
                    RegisterInCache(_campfires, cf.transform, cf);
            }

            foreach (var elev in Resources.FindObjectsOfTypeAll<CageElevator>())
            {
                if (elev != null && elev.gameObject.scene.IsValid())
                    RegisterInCache(_elevators, elev.transform, elev);
            }

            foreach (var candle in Resources.FindObjectsOfTypeAll<DreamCandle>())
            {
                if (candle != null && candle.gameObject.scene.IsValid())
                    RegisterInCache(_candles, candle.transform, candle);
            }

            foreach (var gd in Resources.FindObjectsOfTypeAll<AbstractGhostDoorInterface>())
            {
                if (gd != null && gd.gameObject.scene.IsValid())
                {
                    RegisterInCache(_ghostDoors, gd.transform, gd);
                    gd.OnOpen += HandleGhostDoorOpen;
                    gd.OnClose += HandleGhostDoorClose;
                    _subscribedGhostDoors.Add(gd);
                }
            }

            foreach (var sock in Resources.FindObjectsOfTypeAll<OWItemSocket>())
            {
                if (sock != null && sock.gameObject.scene.IsValid())
                    RegisterInCache(_itemSockets, sock.transform, sock);
            }

            foreach (var item in Resources.FindObjectsOfTypeAll<OWItem>())
            {
                if (item != null && item.gameObject.scene.IsValid())
                    RegisterInCache(_items, item.transform, item);
            }

            foreach (var dock in Resources.FindObjectsOfTypeAll<RaftDock>())
            {
                if (dock != null && dock.gameObject.scene.IsValid())
                {
                    RegisterInCache(_raftDocks, dock.transform, dock);
                    if (RaftDockStartRaftField?.GetValue(dock) is RaftController startRaft && startRaft != null)
                    {
                        string stableId = NormalizePath(GetTransformPath(dock.transform)) + "/StartRaft";
                        _stableIdByRaft[startRaft] = stableId;
                        _rafts[stableId] = startRaft;
                    }
                }
            }

            foreach (var raft in Resources.FindObjectsOfTypeAll<RaftController>())
            {
                if (raft == null || !raft.gameObject.scene.IsValid())
                    continue;

                if (!_stableIdByRaft.TryGetValue(raft, out string stableId) || string.IsNullOrEmpty(stableId))
                {
                    Transform? origParent = raft.GetBody()?.GetOrigParent() ?? raft.transform.parent;
                    string baseId = origParent != null ? NormalizePath(GetTransformPath(origParent) + "/" + raft.name) : "/" + raft.name;
                    if (_rafts.TryGetValue(baseId, out RaftController? existing) && existing != null && existing != raft)
                    {
                        Vector3 lp = raft.transform.localPosition;
                        stableId = $"{baseId}_{Mathf.RoundToInt(lp.x)}_{Mathf.RoundToInt(lp.z)}";
                    }
                    else
                    {
                        stableId = baseId;
                    }
                    _stableIdByRaft[raft] = stableId;
                }

                _rafts[stableId] = raft;
                string curPath = GetTransformPath(raft.transform);
                string curNorm = NormalizePath(curPath);
                if (!_rafts.ContainsKey(curPath))
                    _rafts[curPath] = raft;
                if (!_rafts.ContainsKey(curNorm))
                    _rafts[curNorm] = raft;
            }

            foreach (var dRaft in Resources.FindObjectsOfTypeAll<DreamRaftController>())
            {
                if (dRaft == null || !dRaft.gameObject.scene.IsValid())
                    continue;

                string rawPath = NormalizePath(GetTransformPath(dRaft.transform));
                string stableId = "DreamRaft:" + rawPath;
                if (_dreamRafts.TryGetValue(stableId, out var existingDr) && existingDr != null && existingDr != dRaft)
                {
                    Vector3 lp = dRaft.transform.localPosition;
                    stableId = $"{stableId}_{Mathf.RoundToInt(lp.x)}_{Mathf.RoundToInt(lp.z)}";
                }
                _stableIdByDreamRaft[dRaft] = stableId;
                _dreamRafts[stableId] = dRaft;
            }

            foreach (var carrier in Resources.FindObjectsOfTypeAll<RaftCarrier>())
            {
                if (carrier != null && carrier.gameObject.scene.IsValid())
                    RegisterInCache(_raftCarriers, carrier.transform, carrier);
            }

            foreach (var airlock in Resources.FindObjectsOfTypeAll<GhostAirlock>())
            {
                if (airlock != null && airlock.gameObject.scene.IsValid())
                    RegisterInCache(_ghostAirlocks, airlock.transform, airlock);
            }

            foreach (var pf in Resources.FindObjectsOfTypeAll<PictureFrameDoorInterface>())
            {
                if (pf != null && pf.gameObject.scene.IsValid())
                    RegisterInCache(_pictureFrames, pf.transform, pf);
            }

            foreach (var lcd in Resources.FindObjectsOfTypeAll<LightCodeDoor>())
            {
                if (lcd != null && lcd.gameObject.scene.IsValid())
                    RegisterInCache(_lightCodeDoors, lcd.transform, lcd);
            }

            foreach (var proj in Resources.FindObjectsOfTypeAll<DreamObjectProjector>())
            {
                if (proj != null && proj.gameObject.scene.IsValid())
                    RegisterInCache(_dreamProjectors, proj.transform, proj);
            }

            foreach (var dp in Resources.FindObjectsOfTypeAll<DreamObjectProjection>())
            {
                if (dp != null && dp.gameObject.scene.IsValid())
                    RegisterInCache(_dreamProjections, dp.transform, dp);
            }

            foreach (var tp in Resources.FindObjectsOfTypeAll<DreamTorchRealityProjector>())
            {
                if (tp != null && tp.gameObject.scene.IsValid())
                    RegisterInCache(_torchProjectors, tp.transform, tp);
            }

            _shipHatchController = null;
            _shipHatchInteractZone = null;
            _shipTractorBeamSwitch = null;

            foreach (var hatch in Resources.FindObjectsOfTypeAll<HatchController>())
            {
                if (hatch != null && hatch.gameObject.scene.IsValid())
                {
                    RegisterInCache(_shipHatches, hatch.transform, hatch);
                    if (_shipHatchController == null)
                    {
                        _shipHatchController = hatch;
                        _shipHatchInteractZone = hatch.GetComponent<InteractZone>() ?? (HatchInteractVolField?.GetValue(hatch) as InteractZone);
                        var sphereShape = hatch.GetComponent<SphereShape>();
                        if (sphereShape != null)
                        {
                            sphereShape.radius = 2.5f;
                            sphereShape.center = new Vector3(0f, 0f, 1f);
                        }
                    }
                }
            }

            foreach (var tb in Resources.FindObjectsOfTypeAll<ShipTractorBeamSwitch>())
            {
                if (tb != null && tb.gameObject.scene.IsValid())
                {
                    RegisterInCache(_tractorBeams, tb.transform, tb);
                    if (_shipTractorBeamSwitch == null)
                        _shipTractorBeamSwitch = tb;
                }
            }

            foreach (var ge in Resources.FindObjectsOfTypeAll<AbstractGhostElevatorInterface>())
            {
                if (ge != null && ge.gameObject.scene.IsValid())
                    RegisterInCache(_ghostElevators, ge.transform, ge);
            }

            foreach (var pe in Resources.FindObjectsOfTypeAll<PrisonCellElevator>())
            {
                if (pe != null && pe.gameObject.scene.IsValid())
                    RegisterInCache(_prisonElevators, pe.transform, pe);
            }

            foreach (var ws in Resources.FindObjectsOfTypeAll<WineCellarSwitch>())
            {
                if (ws != null && ws.gameObject.scene.IsValid())
                    RegisterInCache(_wineSwitches, ws.transform, ws);
            }

            foreach (var nDoor in Resources.FindObjectsOfTypeAll<NomaiMultiPartDoor>())
            {
                if (nDoor != null && nDoor.gameObject.scene.IsValid())
                    RegisterInCache(_nomaiDoors, nDoor.transform, nDoor);
            }

            foreach (var sp in Resources.FindObjectsOfTypeAll<SlideProjector>())
            {
                if (sp != null && sp.gameObject.scene.IsValid())
                    RegisterInCache(_slideProjectors, sp.transform, sp);
            }

            foreach (var le in Resources.FindObjectsOfTypeAll<Elevator>())
            {
                if (le != null && le.gameObject.scene.IsValid())
                    RegisterInCache(_linearElevators, le.transform, le);
            }

            foreach (var ne in Resources.FindObjectsOfTypeAll<NomaiElevator>())
            {
                if (ne != null && ne.gameObject.scene.IsValid())
                    RegisterInCache(_nomaiElevators, ne.transform, ne);
            }

            foreach (var dt in Resources.FindObjectsOfTypeAll<DreamTorch>())
            {
                if (dt != null && dt.gameObject.scene.IsValid())
                    RegisterInCache(_dreamTorches, dt.transform, dt);
            }

            foreach (var oc in Resources.FindObjectsOfTypeAll<OldDreamCandle>())
            {
                if (oc != null && oc.gameObject.scene.IsValid())
                    RegisterInCache(_oldDreamCandles, oc.transform, oc);
            }

            foreach (var hc in Resources.FindObjectsOfTypeAll<HauntedCandle>())
            {
                if (hc != null && hc.gameObject.scene.IsValid())
                    RegisterInCache(_hauntedCandles, hc.transform, hc);
            }

            foreach (var gw in Resources.FindObjectsOfTypeAll<NomaiGateway>())
            {
                if (gw != null && gw.gameObject.scene.IsValid())
                    RegisterInCache(_nomaiGateways, gw.transform, gw);
            }

            foreach (var sc in Resources.FindObjectsOfTypeAll<SarcophagusController>())
            {
                if (sc != null && sc.gameObject.scene.IsValid())
                    RegisterInCache(_sarcophagi, sc.transform, sc);
            }

            foreach (var ec in Resources.FindObjectsOfTypeAll<EclipseCodeController3>())
            {
                if (ec != null && ec.gameObject.scene.IsValid())
                    RegisterInCache(_eclipseCodes, ec.transform, ec);
            }

            foreach (var rd in Resources.FindObjectsOfTypeAll<RotaryDial>())
            {
                if (rd != null && rd.gameObject.scene.IsValid())
                    RegisterInCache(_rotaryDials, rd.transform, rd);
            }

            foreach (var gb in Resources.FindObjectsOfTypeAll<GhostBrain>())
            {
                if (gb != null && gb.gameObject.scene.IsValid())
                    RegisterInCache(_ghostBrains, gb.transform, gb);
            }

            if (!_messengersRegistered)
            {
                try
                {
                    GlobalMessenger.AddListener("EnterDreamWorld", OnEnterDreamWorld);
                    GlobalMessenger.AddListener("ExitDreamWorld", OnExitDreamWorld);
                    GlobalMessenger.AddListener("WarpPlayer", OnWarpPlayer);
                    _messengersRegistered = true;
                }
                catch { }
            }

            _cachesBuilt = true;
            ReapplyKnownStates();
        }

        private static void EnsureBuiltAndReapply()
        {
            if (!_cachesBuilt)
                RebuildWorldCaches();
            else
                ReapplyKnownStates();
        }

        private static void OnEnterDreamWorld() => EnsureBuiltAndReapply();

        private static void OnExitDreamWorld() => EnsureBuiltAndReapply();

        private static void OnWarpPlayer() => EnsureBuiltAndReapply();

        private static string BuildWorldKey(WorldObjectKind kind, string objectPath) =>
            $"{(byte)kind}:{objectPath}";

        private static void RecordWorldState(WorldObjectStatePacket pkt)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.ObjectPath))
                return;
            // Do not replay transient relative triggers across reloads/warps
            if (pkt.Kind == WorldObjectKind.RaftCarrier || pkt.Kind == WorldObjectKind.RaftDock || pkt.Kind == WorldObjectKind.SlideProjector)
                return;
            if (pkt.Kind == WorldObjectKind.GhostElevator && pkt.StateValue == 2)
                return;
            _knownWorldStates[$"{(byte)pkt.Kind}:{pkt.ObjectPath}"] = pkt;
        }

        public static void ReapplyKnownStates()
        {
            if (_knownWorldStates.Count == 0 && _knownSocketStates.Count == 0)
                return;

            var worldSnapshot = new List<WorldObjectStatePacket>(_knownWorldStates.Values);
            // Apply NomaiSlot states first so slot-driven controllers (e.g. NomaiElevator, NomaiGateway)
            // fire first and are then immediately snapped by their own recorded Immediate state.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < worldSnapshot.Count; i++)
                {
                    var src = worldSnapshot[i];
                    bool isSlot = src.Kind == WorldObjectKind.NomaiSlot;
                    if ((pass == 0 && !isSlot) || (pass == 1 && isSlot))
                        continue;

                    var immediateCopy = new WorldObjectStatePacket
                    {
                        Kind = src.Kind,
                        ObjectPath = src.ObjectPath,
                        TargetPath = src.TargetPath,
                        StateValue = src.StateValue,
                        Immediate = true
                    };
                    ApplyWorldObjectState(immediateCopy);
                }
            }

            var socketSnapshot = new List<ItemSocketSyncPacket>(_knownSocketStates.Values);
            for (int i = 0; i < socketSnapshot.Count; i++)
            {
                ApplyItemSocketSync(socketSnapshot[i]);
            }
        }

        public static void ClearCaches()
        {
            for (int i = 0; i < _subscribedSlots.Count; i++)
            {
                if (_subscribedSlots[i] != null)
                {
                    _subscribedSlots[i].OnSlotActivated -= HandleSlotActivated;
                    _subscribedSlots[i].OnSlotDeactivated -= HandleSlotDeactivated;
                }
            }
            _subscribedSlots.Clear();

            for (int i = 0; i < _subscribedGhostDoors.Count; i++)
            {
                if (_subscribedGhostDoors[i] != null)
                {
                    _subscribedGhostDoors[i].OnOpen -= HandleGhostDoorOpen;
                    _subscribedGhostDoors[i].OnClose -= HandleGhostDoorClose;
                }
            }
            _subscribedGhostDoors.Clear();

            _doors.Clear();
            _slots.Clear();
            _orbs.Clear();
            _campfires.Clear();
            _elevators.Clear();
            _candles.Clear();
            _ghostDoors.Clear();
            _itemSockets.Clear();
            _items.Clear();
            _rafts.Clear();
            _stableIdByRaft.Clear();
            _dreamRafts.Clear();
            _stableIdByDreamRaft.Clear();
            _raftCarriers.Clear();
            _raftDocks.Clear();
            _ghostAirlocks.Clear();
            _pictureFrames.Clear();
            _lightCodeDoors.Clear();
            _dreamProjectors.Clear();
            _dreamProjections.Clear();
            _torchProjectors.Clear();
            _shipHatches.Clear();
            _tractorBeams.Clear();
            _ghostElevators.Clear();
            _prisonElevators.Clear();
            _wineSwitches.Clear();
            _nomaiDoors.Clear();
            _slideProjectors.Clear();
            _linearElevators.Clear();
            _nomaiElevators.Clear();
            _dreamTorches.Clear();
            _oldDreamCandles.Clear();
            _hauntedCandles.Clear();
            _nomaiGateways.Clear();
            _sarcophagi.Clear();
            _eclipseCodes.Clear();
            _rotaryDials.Clear();
            _ghostBrains.Clear();
            _sharedShipAttachPoint = null;
            _isBuckledToShip = false;
            _nativeSensorIlluminatedTime.Clear();
            _remotelyDrivenRaftBodies.Clear();
            _lastRemoteRaftCarryTime = -100f;
            _cachesBuilt = false;
        }

        public static IReadOnlyCollection<RaftController> GetActiveRafts()
        {
            if (!_cachesBuilt)
                RebuildWorldCaches();
            return _stableIdByRaft.Count > 0 ? (IReadOnlyCollection<RaftController>)_stableIdByRaft.Keys : _rafts.Values;
        }

        public static string GetStableRaftId(RaftController raft)
        {
            if (raft == null)
                return string.Empty;
            if (!_cachesBuilt)
                RebuildWorldCaches();
            if (_stableIdByRaft.TryGetValue(raft, out string id) && !string.IsNullOrEmpty(id))
                return id;
            return GetTransformPath(raft.transform);
        }

        public static IReadOnlyCollection<DreamRaftController> GetActiveDreamRafts()
        {
            if (!_cachesBuilt)
                RebuildWorldCaches();
            return _stableIdByDreamRaft.Count > 0 ? (IReadOnlyCollection<DreamRaftController>)_stableIdByDreamRaft.Keys : _dreamRafts.Values;
        }

        public static string GetStableDreamRaftId(DreamRaftController dRaft)
        {
            if (dRaft == null)
                return string.Empty;
            if (!_cachesBuilt)
                RebuildWorldCaches();
            if (_stableIdByDreamRaft.TryGetValue(dRaft, out string id) && !string.IsNullOrEmpty(id))
                return id;
            return "DreamRaft:" + NormalizePath(GetTransformPath(dRaft.transform));
        }

        public static OWRigidbody? GetDreamRaftBody(DreamRaftController? dRaft)
        {
            if (dRaft == null)
                return null;
            return (DreamRaftBodyField?.GetValue(dRaft) as OWRigidbody) ?? dRaft.GetComponent<OWRigidbody>();
        }

        public static string GetTransformPath(Transform tf)
        {
            var segments = new Stack<string>();
            Transform? curr = tf;
            while (curr != null)
            {
                if (curr.parent == null)
                    segments.Push(curr.name);
                else
                    segments.Push($"{curr.name}[{curr.GetSiblingIndex()}]");
                curr = curr.parent;
            }
            return "/" + string.Join("/", segments);
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            int firstSlash = path.IndexOf('/', 1);
            if (firstSlash < 0)
            {
                int bracket = path.IndexOf('[');
                return bracket > 0 ? path.Substring(0, bracket) : path;
            }
            string rootPart = path.Substring(1, firstSlash - 1);
            int b = rootPart.IndexOf('[');
            if (b > 0) rootPart = rootPart.Substring(0, b);
            return "/" + rootPart + path.Substring(firstSlash);
        }

        private static bool TryFind<T>(Dictionary<string, T> dict, string path, out T? val) where T : class
        {
            if (dict.TryGetValue(path, out val))
                return true;
            string norm = NormalizePath(path);
            if (!string.Equals(norm, path, StringComparison.Ordinal) && dict.TryGetValue(norm, out val))
                return true;
            val = null;
            return false;
        }

        private static void RegisterInCache<T>(Dictionary<string, T> dict, Transform tf, T item)
        {
            string path = GetTransformPath(tf);
            dict[path] = item;
            string norm = NormalizePath(path);
            if (!string.Equals(norm, path, StringComparison.Ordinal))
                dict[norm] = item;
        }

        public static List<string> CollectLocalRevealedFacts()
        {
            var result = new List<string>();
            ShipLogManager? mgr = Locator.GetShipLogManager();
            if (mgr == null)
                return result;

            var entries = mgr.GetEntryList();
            if (entries == null)
                return result;

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null) continue;

                var rumors = entry.GetRumorFacts();
                if (rumors != null)
                {
                    for (int j = 0; j < rumors.Count; j++)
                    {
                        var fact = rumors[j];
                        if (fact != null && fact.IsRevealed())
                            result.Add(fact.GetID());
                    }
                }

                var explores = entry.GetExploreFacts();
                if (explores != null)
                {
                    for (int j = 0; j < explores.Count; j++)
                    {
                        var fact = explores[j];
                        if (fact != null && fact.IsRevealed())
                            result.Add(fact.GetID());
                    }
                }
            }

            return result;
        }

        public static int ApplyShipLogFacts(List<string> factIds, bool showNotification)
        {
            if (factIds == null || factIds.Count == 0)
                return 0;

            ShipLogManager? mgr = Locator.GetShipLogManager();
            if (mgr == null)
                return 0;

            int revealedCount = 0;
            RunSuppressed(() =>
            {
                for (int i = 0; i < factIds.Count; i++)
                {
                    string id = factIds[i];
                    if (string.IsNullOrEmpty(id))
                        continue;

                    if (mgr.GetFact(id) != null && !mgr.IsFactRevealed(id))
                    {
                        if (mgr.RevealFact(id, saveGame: showNotification, showNotification: showNotification))
                            revealedCount++;
                    }
                }

                if (!showNotification && revealedCount > 0)
                {
                    try { PlayerData.SaveCurrentGame(); } catch { }
                }
            });

            return revealedCount;
        }

        public static void ApplyWorldObjectState(WorldObjectStatePacket obj)
        {
            if (obj == null || string.IsNullOrEmpty(obj.ObjectPath))
                return;

            RecordWorldState(obj);
            _recentRemoteApplyTimes[BuildWorldKey(obj.Kind, obj.ObjectPath)] = (obj.StateValue, Time.unscaledTime);

            if (!_cachesBuilt)
                RebuildWorldCaches();

            RunSuppressed(() =>
            {
                switch (obj.Kind)
                {
                    case WorldObjectKind.Door:
                        var playerTf = Locator.GetPlayerTransform();
                        if (TryFind(_doors, obj.ObjectPath, out AbstractDoor? door) && door != null)
                        {
                            bool shouldOpen = obj.StateValue == 1;
                            bool farAway = playerTf != null && (playerTf.position - door.transform.position).sqrMagnitude > 1600f;
                            if (obj.Immediate || farAway)
                                door.SetOpenImmediate(shouldOpen);
                            else if (shouldOpen && !door.IsOpen())
                                door.Open();
                            else if (!shouldOpen && door.IsOpen())
                                door.Close();
                        }
                        else if (TryFind(_ghostAirlocks, obj.ObjectPath, out GhostAirlock? airlock) && airlock != null)
                        {
                            bool farAway = playerTf != null && (playerTf.position - airlock.transform.position).sqrMagnitude > 1600f;
                            if (obj.Immediate || farAway)
                            {
                                var innerDoor = GhostAirlockInnerDoorField?.GetValue(airlock) as RotatingDoor;
                                var outerDoor = GhostAirlockOuterDoorField?.GetValue(airlock) as RotatingDoor;
                                var atmoVol = GhostAirlockAtmosphereVolField?.GetValue(airlock) as OWTriggerVolume;
                                if (obj.StateValue == 1)
                                {
                                    outerDoor?.SetOpenImmediate(false);
                                    innerDoor?.SetOpenImmediate(true);
                                    GhostAirlockPressurizedField?.SetValue(airlock, true);
                                    GhostAirlockBothDoorsClosedField?.SetValue(airlock, false);
                                    atmoVol?.SetTriggerActivation(true);
                                    if (GhostAirlockInterfaceField?.GetValue(airlock) is AirlockInterface iface)
                                        iface.SetStartingPosition(true);
                                }
                                else if (obj.StateValue == 0)
                                {
                                    innerDoor?.SetOpenImmediate(false);
                                    outerDoor?.SetOpenImmediate(true);
                                    GhostAirlockPressurizedField?.SetValue(airlock, false);
                                    GhostAirlockBothDoorsClosedField?.SetValue(airlock, false);
                                    atmoVol?.SetTriggerActivation(false);
                                    if (GhostAirlockInterfaceField?.GetValue(airlock) is AirlockInterface iface)
                                        iface.SetStartingPosition(false);
                                }
                                else
                                {
                                    outerDoor?.SetOpenImmediate(false);
                                    innerDoor?.SetOpenImmediate(false);
                                    GhostAirlockPressurizedField?.SetValue(airlock, false);
                                    GhostAirlockBothDoorsClosedField?.SetValue(airlock, true);
                                    atmoVol?.SetTriggerActivation(false);
                                }
                            }
                            else if (obj.StateValue == 2)
                            {
                                GhostAirlockOnRotate?.Invoke(airlock, null);
                            }
                            else if (obj.StateValue == 1)
                            {
                                var innerDoor = GhostAirlockInnerDoorField?.GetValue(airlock) as RotatingDoor;
                                var outerDoor = GhostAirlockOuterDoorField?.GetValue(airlock) as RotatingDoor;
                                if (outerDoor != null && (outerDoor.IsOpen() || outerDoor.IsOpening()))
                                    outerDoor.Close();
                                if (innerDoor == null || (!innerDoor.IsOpen() && !innerDoor.IsOpening()))
                                    GhostAirlockOnOpen?.Invoke(airlock, null);
                                if (GhostAirlockInterfaceField?.GetValue(airlock) is AirlockInterface iface)
                                    iface.SetStartingPosition(true);
                            }
                            else
                            {
                                var innerDoor = GhostAirlockInnerDoorField?.GetValue(airlock) as RotatingDoor;
                                var outerDoor = GhostAirlockOuterDoorField?.GetValue(airlock) as RotatingDoor;
                                if (innerDoor != null && (innerDoor.IsOpen() || innerDoor.IsOpening()))
                                    innerDoor.Close();
                                if (outerDoor == null || (!outerDoor.IsOpen() && !outerDoor.IsOpening()))
                                    GhostAirlockOnClose?.Invoke(airlock, null);
                                if (GhostAirlockInterfaceField?.GetValue(airlock) is AirlockInterface iface)
                                    iface.SetStartingPosition(false);
                            }
                        }
                        else if (TryFind(_pictureFrames, obj.ObjectPath, out PictureFrameDoorInterface? pf) && pf != null)
                        {
                            bool shouldOpen = obj.StateValue == 1;
                            var pfDoor = PictureFrameDoorField?.GetValue(pf) as RotatingDoor;
                            if (pfDoor == null || pfDoor.IsOpen() != shouldOpen)
                                PictureFrameToggle?.Invoke(pf, null);
                            else
                                PictureFrameUpdatePrompt?.Invoke(pf, null);
                        }
                        else if (TryFind(_lightCodeDoors, obj.ObjectPath, out LightCodeDoor? lcd) && lcd != null)
                        {
                            LightCodeDoorSetActive?.Invoke(lcd, new object[] { obj.StateValue == 1 });
                        }
                        else if (TryFind(_ghostDoors, obj.ObjectPath, out AbstractGhostDoorInterface? ghostDoor) && ghostDoor != null)
                        {
                            bool shouldOpen = obj.StateValue == 1;
                            ghostDoor.SetStartingPosition(shouldOpen);
                            if (shouldOpen)
                                GhostDoorCallOpen?.Invoke(ghostDoor, null);
                            else
                                GhostDoorCallClose?.Invoke(ghostDoor, null);
                        }
                        break;

                    case WorldObjectKind.NomaiSlot:
                        if (TryFind(_slots, obj.ObjectPath, out NomaiInterfaceSlot? slot) && slot != null)
                        {
                            if (obj.StateValue == 1 && !string.IsNullOrEmpty(obj.TargetPath) &&
                                TryFind(_orbs, obj.TargetPath, out NomaiInterfaceOrb? orb) && orb != null)
                            {
                                if (!slot.IsActivated() || slot.GetOccupyingInterfaceOrb() != orb)
                                {
                                    Vector3 slotPos = slot.transform.position;
                                    orb.transform.position = slotPos;
                                    if (NomaiOrbBodyField?.GetValue(orb) is OWRigidbody orbBody)
                                        orbBody.SetPosition(slotPos);
                                    Physics.SyncTransforms();

                                    var prevSlot = NomaiOrbOccupiedSlotField?.GetValue(orb) as NomaiInterfaceSlot;
                                    if (prevSlot != null && prevSlot != slot)
                                    {
                                        // Must set _isBeingDragged = true so attractive prevSlot actually checks exit radius
                                        NomaiOrbDraggingField?.SetValue(orb, true);
                                        NomaiOrbCheckCollisionMethod?.Invoke(orb, new object[] { false });
                                    }
                                    NomaiOrbDraggingField?.SetValue(orb, false);
                                    NomaiOrbCheckCollisionMethod?.Invoke(orb, new object[] { false });
                                }
                            }
                            else if (obj.StateValue == 0 && slot.IsActivated())
                            {
                                var occupiedOrb = slot.GetOccupyingInterfaceOrb();
                                if (occupiedOrb != null)
                                {
                                    if ((occupiedOrb.transform.position - slot.transform.position).sqrMagnitude <= 0.04f)
                                    {
                                        Vector3 targetPos = ComputeOrbDeactivatePosition(occupiedOrb, slot);
                                        occupiedOrb.transform.position = targetPos;
                                        if (NomaiOrbBodyField?.GetValue(occupiedOrb) is OWRigidbody orbBody)
                                        {
                                            orbBody.SetPosition(targetPos);
                                            if (NomaiOrbParentBodyField?.GetValue(occupiedOrb) is OWRigidbody parentBody)
                                                orbBody.SetVelocity(parentBody.GetPointVelocity(targetPos));
                                        }
                                        Physics.SyncTransforms();
                                    }
                                    // Attractive slots ignore CheckOrbCollision when _isBeingDragged == false
                                    NomaiOrbDraggingField?.SetValue(occupiedOrb, true);
                                    NomaiOrbCheckCollisionMethod?.Invoke(occupiedOrb, new object[] { false });
                                    NomaiOrbDraggingField?.SetValue(occupiedOrb, false);
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.Campfire:
                        if (TryFind(_campfires, obj.ObjectPath, out Campfire? cf) && cf != null)
                        {
                            var targetState = (Campfire.State)obj.StateValue;
                            if (cf.GetState() != targetState)
                                cf.SetState(targetState, true);
                        }
                        break;

                    case WorldObjectKind.Elevator:
                        if (TryFind(_elevators, obj.ObjectPath, out CageElevator? elev) && elev != null)
                        {
                            var destinations = CageElevDestinationsField?.GetValue(elev) as ElevatorDestination[];
                            int targetIdx = (destinations != null && destinations.Length > 0)
                                ? Mathf.Clamp(obj.StateValue, 0, destinations.Length - 1)
                                : Mathf.Max(0, obj.StateValue);
                            int currDest = CageElevDestIdxField != null ? (int)CageElevDestIdxField.GetValue(elev) : -1;

                            var ghostIface = CageElevGhostInterfaceField?.GetValue(elev);
                            if (ghostIface is ElevatorGearInterface gear)
                                ElevatorGearGoingDownField?.SetValue(gear, targetIdx > 0);
                            else if (ghostIface is EclipseElevatorController eclipseCtrl)
                                EclipseElevSetStartPosMethod?.Invoke(eclipseCtrl, new object[] { targetIdx > 0 });

                            if (obj.Immediate)
                            {
                                CageElevFromIdxField?.SetValue(elev, targetIdx);
                                CageElevDestIdxField?.SetValue(elev, targetIdx);
                                CageElevSetReachedMethod?.Invoke(elev, new object[] { true, true, true });
                                if (CageElevOneShotAudioField?.GetValue(elev) is OWAudioSource oneShot && oneShot.isPlaying)
                                    oneShot.Stop();
                                bool hasWarp = CageElevHasWarpField != null && (bool)CageElevHasWarpField.GetValue(elev);
                                if (hasWarp)
                                {
                                    bool passedWarp = targetIdx > 0;
                                    CageElevWillPassWarpField?.SetValue(elev, false);
                                    CageElevHasPassedWarpField?.SetValue(elev, passedWarp);
                                    CageElevTeleportChainsProp?.SetValue(elev, passedWarp, null);
                                }
                                CageElevUpdateChainsMethod?.Invoke(elev, null);
                            }
                            else if (currDest != targetIdx)
                            {
                                CageElevGoToFloorMethod?.Invoke(elev, new object[] { targetIdx });
                            }
                        }
                        break;

                    case WorldObjectKind.DreamCandle:
                        if (TryFind(_candles, obj.ObjectPath, out DreamCandle? candle) && candle != null)
                        {
                            candle.SetLit(obj.StateValue == 1, playAudio: !obj.Immediate, instant: obj.Immediate);
                        }
                        break;

                    case WorldObjectKind.GhostDoor:
                        if (TryFind(_ghostDoors, obj.ObjectPath, out AbstractGhostDoorInterface? gd) && gd != null)
                        {
                            bool shouldOpen = obj.StateValue == 1;
                            gd.SetStartingPosition(shouldOpen);
                            if (shouldOpen)
                                GhostDoorCallOpen?.Invoke(gd, null);
                            else
                                GhostDoorCallClose?.Invoke(gd, null);
                        }
                        break;

                    case WorldObjectKind.RaftCarrier:
                        if (!obj.Immediate && TryFind(_raftCarriers, obj.ObjectPath, out RaftCarrier? carrier) && carrier != null)
                        {
                            RaftController? raft = null;
                            if (!string.IsNullOrEmpty(obj.TargetPath))
                                TryFind(_rafts, obj.TargetPath, out raft);

                            if (raft != null)
                            {
                                // Stop overwriting raft from network while carrier crane lifts it
                                _remoteRaftStates.Remove(obj.TargetPath);

                                GameObject detectorObj = FindRaftDetectorObject(raft);

                                // If raft hasn't entered the carrier beam locally yet, align it (carrying local player safely)
                                OWRigidbody? raftBody = raft.GetBody();
                                if (raftBody != null)
                                {
                                    Vector3 toCarrier = carrier.transform.position - raftBody.GetPosition();
                                    Vector3 horiz = Vector3.ProjectOnPlane(toCarrier, raft.transform.up);
                                    if (horiz.sqrMagnitude > 6.25f && horiz.sqrMagnitude < 400f)
                                    {
                                        OWRigidbody? playerBody = Locator.GetPlayerBody();
                                        bool playerOnRaft = playerBody != null && !PlayerState.IsAttached() &&
                                            (raft.IsPlayerRiding(false) || (playerBody.GetPosition() - raftBody.GetPosition()).sqrMagnitude < 20f);

                                        Vector3 relPos = Vector3.zero;
                                        Quaternion relRot = Quaternion.identity;
                                        Vector3 relVel = Vector3.zero;
                                        if (playerOnRaft && playerBody != null)
                                        {
                                            relPos = raft.transform.InverseTransformPoint(playerBody.GetPosition());
                                            relRot = Quaternion.Inverse(raft.transform.rotation) * playerBody.GetRotation();
                                            relVel = playerBody.GetVelocity() - raftBody.GetVelocity();
                                        }

                                        raftBody.SetPosition(raftBody.GetPosition() + horiz * 0.85f);
                                        Physics.SyncTransforms();

                                        if (playerOnRaft && playerBody != null)
                                        {
                                            playerBody.SetPosition(raft.transform.TransformPoint(relPos));
                                            playerBody.SetRotation(raft.transform.rotation * relRot);
                                            playerBody.SetVelocity(raftBody.GetVelocity() + relVel);
                                            Physics.SyncTransforms();
                                        }
                                    }
                                }

                                RaftCarrierOnEntryMethod?.Invoke(carrier, new object[] { detectorObj });
                            }
                        }
                        break;

                    case WorldObjectKind.DreamObjectProjector:
                        if (TryFind(_dreamProjectors, obj.ObjectPath, out DreamObjectProjector? proj) && proj != null)
                        {
                            bool targetLit = obj.StateValue == 1;
                            if (proj.isLit != targetLit)
                            {
                                proj.SetLit(targetLit);
                            }
                        }
                        break;

                    case WorldObjectKind.DreamProjection:
                        if (TryFind(_dreamProjections, obj.ObjectPath, out DreamObjectProjection? dp) && dp != null)
                        {
                            bool shouldBeVisible = obj.StateValue == 1;
                            if (dp.IsVisible() != shouldBeVisible)
                            {
                                if (obj.Immediate)
                                    dp.SetVisibleImmediate(shouldBeVisible, true);
                                else
                                    dp.SetVisible(shouldBeVisible);
                            }
                        }
                        break;

                    case WorldObjectKind.TorchProjector:
                        if (TryFind(_torchProjectors, obj.ObjectPath, out DreamTorchRealityProjector? tp) && tp != null)
                        {
                            if (obj.StateValue == 1)
                                TorchOnDetectLight?.Invoke(tp, null);
                            else
                                TorchOnDetectDarkness?.Invoke(tp, null);
                        }
                        break;

                    case WorldObjectKind.RaftDock:
                        if (!obj.Immediate && TryFind(_raftDocks, obj.ObjectPath, out RaftDock? dock) && dock != null)
                        {
                            RaftDockOnPressInteractMethod?.Invoke(dock, null);
                        }
                        break;

                    case WorldObjectKind.ShipHatch:
                        if (TryFind(_shipHatches, obj.ObjectPath, out HatchController? hatch) && hatch != null)
                        {
                            bool targetOpen = obj.StateValue == 1;
                            if (obj.Immediate)
                            {
                                HatchOpeningField?.SetValue(hatch, false);
                                HatchClosingField?.SetValue(hatch, false);
                                if (HatchOpenTimeField != null && HatchTimeSinceRotField != null)
                                    HatchTimeSinceRotField.SetValue(hatch, (float)HatchOpenTimeField.GetValue(hatch));
                                if (HatchTransformField?.GetValue(hatch) is Transform hatchTf)
                                {
                                    Quaternion q = targetOpen
                                        ? (HatchOpenedQuatField != null ? (Quaternion)HatchOpenedQuatField.GetValue(hatch) : hatchTf.localRotation)
                                        : (HatchClosedQuatField != null ? (Quaternion)HatchClosedQuatField.GetValue(hatch) : hatchTf.localRotation);
                                    hatchTf.localRotation = q;
                                }
                                if (HatchObjectField?.GetValue(hatch) is GameObject hatchObj)
                                    hatchObj.SetActive(!targetOpen);
                                hatch.enabled = false;
                                EnsureHatchInteractReady(hatch, closed: !targetOpen);
                                break;
                            }

                            bool isCurrentlyOpen = IsHatchOpenOrOpening(hatch);
                            if (targetOpen && !isCurrentlyOpen)
                            {
                                HatchOpenMethod?.Invoke(hatch, null);
                            }
                            else if (!targetOpen && isCurrentlyOpen)
                            {
                                HatchCloseMethod?.Invoke(hatch, null);
                            }
                            else if (!targetOpen)
                            {
                                // Even if hatch looked closed locally, guarantee Player 2's exterior "Open Hatch" interact prompt is ready!
                                EnsureHatchInteractReady(hatch, closed: true);
                            }

                            if (!targetOpen && hatch.transform.parent != null)
                            {
                                foreach (var childTb in hatch.transform.parent.GetComponentsInChildren<ShipTractorBeamSwitch>(true))
                                {
                                    if (childTb != null)
                                        childTb.DeactivateTractorBeam();
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.ShipTractorBeam:
                        if (TryFind(_tractorBeams, obj.ObjectPath, out ShipTractorBeamSwitch? tb) && tb != null)
                        {
                            // Never force-activate upward tractor beam while the local player is still inside/buckled in the ship;
                            // doing so blasts them back up and prevents them from dropping out the hatch.
                            if (obj.StateValue == 1)
                            {
                                if (!PlayerState.IsInsideShip() && !IsBuckledToSharedShip && !PlayerState.AtFlightConsole())
                                    tb.ActivateTractorBeam();
                            }
                            else
                            {
                                tb.DeactivateTractorBeam();
                            }
                        }
                        break;

                    case WorldObjectKind.GhostElevator:
                        if (!obj.Immediate && obj.StateValue != 2 && TryFind(_ghostElevators, obj.ObjectPath, out AbstractGhostElevatorInterface? ge) && ge != null)
                        {
                            if (obj.StateValue == 1)
                                GhostElevCallUp?.Invoke(ge, null);
                            else if (obj.StateValue == 0)
                                GhostElevCallDown?.Invoke(ge, null);
                        }
                        break;

                    case WorldObjectKind.PrisonCellElevator:
                        if (TryFind(_prisonElevators, obj.ObjectPath, out PrisonCellElevator? pe) && pe != null)
                        {
                            var floors = PrisonElevFloorsField?.GetValue(pe) as Transform[];
                            int floorIdx = (floors != null && floors.Length > 0)
                                ? Mathf.Clamp(obj.StateValue, 0, floors.Length - 1)
                                : Mathf.Max(0, obj.StateValue);
                            if (obj.Immediate)
                            {
                                PrisonElevTargetFloorField?.SetValue(pe, floorIdx);
                                pe.enabled = false;
                                if (PrisonElevLoopAudioField?.GetValue(pe) is OWAudioSource loopAudio && loopAudio.isPlaying)
                                    loopAudio.Stop();
                                PrisonElevSuspendAtTargetMethod?.Invoke(pe, new object[] { true });
                                PrisonElevTryOpenDoorMethod?.Invoke(pe, null);
                            }
                            else
                            {
                                int currTarget = PrisonElevTargetFloorField != null ? (int)PrisonElevTargetFloorField.GetValue(pe) : -1;
                                if (currTarget != floorIdx)
                                    PrisonElevCallToFloor?.Invoke(pe, new object[] { floorIdx });
                            }
                        }
                        break;

                    case WorldObjectKind.WineCellarSwitch:
                        if (TryFind(_wineSwitches, obj.ObjectPath, out WineCellarSwitch? ws) && ws != null)
                        {
                            WineSwitchOnPressInteract?.Invoke(ws, null);
                        }
                        break;

                    case WorldObjectKind.NomaiMultiPartDoor:
                        if (TryFind(_nomaiDoors, obj.ObjectPath, out NomaiMultiPartDoor? nDoor) && nDoor != null)
                        {
                            if (obj.StateValue == 1 && !nDoor.IsOpen() && !nDoor.IsOpening())
                                nDoor.Open(null);
                            else if (obj.StateValue == 0 && (nDoor.IsOpen() || nDoor.IsOpening()))
                                nDoor.Close(null);
                            else if (obj.StateValue == 2 && !obj.Immediate)
                                nDoor.Cycle(null);
                        }
                        break;

                    case WorldObjectKind.SlideProjector:
                        if (!obj.Immediate && TryFind(_slideProjectors, obj.ObjectPath, out SlideProjector? sp) && sp != null)
                        {
                            if (obj.StateValue == 1)
                                SlideProjectorNextSlideMethod?.Invoke(sp, null);
                            else if (obj.StateValue == 2 || obj.StateValue == -1)
                                SlideProjectorPrevSlideMethod?.Invoke(sp, null);
                        }
                        break;

                    case WorldObjectKind.LinearElevator:
                        if (TryFind(_linearElevators, obj.ObjectPath, out Elevator? linElev) && linElev != null)
                        {
                            bool targetGoingToEnd = obj.StateValue == 1;
                            bool curGoingToEnd = LinearElevGoingToEndField != null && (bool)LinearElevGoingToEndField.GetValue(linElev);
                            Vector3 startPos = LinearElevStartPosField != null ? (Vector3)LinearElevStartPosField.GetValue(linElev) : linElev.transform.localPosition;
                            Vector3 endPos = LinearElevEndPosField != null ? (Vector3)LinearElevEndPosField.GetValue(linElev) : linElev.transform.localPosition;
                            Vector3 targetPos = targetGoingToEnd ? endPos : startPos;

                            if (obj.Immediate)
                            {
                                if (curGoingToEnd != targetGoingToEnd)
                                {
                                    var vol = LinearElevInteractVolField?.GetValue(linElev) as SingleInteractionVolume;
                                    vol?.transform.Rotate(0f, 180f, 0f);
                                }
                                LinearElevGoingToEndField?.SetValue(linElev, targetGoingToEnd);
                                LinearElevHasGoneUpField?.SetValue(linElev, targetGoingToEnd);
                                LinearElevInitPosField?.SetValue(linElev, targetPos);
                                LinearElevTargetPosField?.SetValue(linElev, targetPos);
                                linElev.enabled = false;
                                linElev.transform.localPosition = targetPos;
                                Physics.SyncTransforms();
                                var lp = LinearElevAudioLPField?.GetValue(linElev) as OWAudioSource;
                                if (lp != null && lp.isPlaying)
                                    lp.Stop();
                                var interact = LinearElevInteractVolField?.GetValue(linElev) as SingleInteractionVolume;
                                if (interact != null)
                                {
                                    interact.ResetInteraction();
                                    interact.EnableInteraction();
                                }
                            }
                            else
                            {
                                bool alreadyStoppedAtTarget = !linElev.enabled && curGoingToEnd == targetGoingToEnd && (linElev.transform.localPosition - targetPos).sqrMagnitude < 0.01f;
                                bool alreadyMovingToTarget = linElev.enabled && curGoingToEnd == targetGoingToEnd;
                                if (!alreadyStoppedAtTarget && !alreadyMovingToTarget)
                                {
                                    if (curGoingToEnd != targetGoingToEnd)
                                    {
                                        var vol = LinearElevInteractVolField?.GetValue(linElev) as SingleInteractionVolume;
                                        vol?.transform.Rotate(0f, 180f, 0f);
                                    }
                                    LinearElevGoingToEndField?.SetValue(linElev, targetGoingToEnd);
                                    LinearElevHasGoneUpField?.SetValue(linElev, !targetGoingToEnd);
                                    LinearElevTargetPosField?.SetValue(linElev, targetPos);
                                    LinearElevStartLiftMethod?.Invoke(linElev, null);
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.NomaiElevator:
                        if (TryFind(_nomaiElevators, obj.ObjectPath, out NomaiElevator? nomaiElev) && nomaiElev != null)
                        {
                            bool goUp = obj.StateValue == 1;
                            var root = NomaiElevRootField?.GetValue(nomaiElev) as Transform;
                            float startLowerY = NomaiElevStartLowerPosField != null ? (float)NomaiElevStartLowerPosField.GetValue(nomaiElev) : 0f;
                            float gain = NomaiElevGainField != null ? (float)NomaiElevGainField.GetValue(nomaiElev) : 0f;
                            float targetY = goUp ? startLowerY + gain : startLowerY;

                            if (obj.Immediate)
                            {
                                NomaiElevGoingUpField?.SetValue(nomaiElev, false);
                                NomaiElevGoingDownField?.SetValue(nomaiElev, false);
                                NomaiElevSpeedField?.SetValue(nomaiElev, 0f);
                                nomaiElev.enabled = false;
                                if (NomaiElevAudioField?.GetValue(nomaiElev) is OWAudioSource elevAudio && elevAudio.isPlaying)
                                    elevAudio.Stop();
                                if (root != null)
                                {
                                    Vector3 lp = root.localPosition;
                                    lp.y = targetY;
                                    root.localPosition = lp;
                                    Physics.SyncTransforms();
                                }
                            }
                            else
                            {
                                bool curUp = NomaiElevGoingUpField != null && (bool)NomaiElevGoingUpField.GetValue(nomaiElev);
                                bool curDown = NomaiElevGoingDownField != null && (bool)NomaiElevGoingDownField.GetValue(nomaiElev);
                                float curY = root != null ? root.localPosition.y : targetY;
                                bool alreadyAtTarget = !nomaiElev.enabled && Mathf.Abs(curY - targetY) < 0.05f;
                                if (!alreadyAtTarget && ((goUp && !curUp) || (!goUp && !curDown)))
                                {
                                    if (goUp)
                                        NomaiElevUpMethod?.Invoke(nomaiElev, new object?[] { null });
                                    else
                                        NomaiElevDownMethod?.Invoke(nomaiElev, new object?[] { null });
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.DreamTorch:
                        if (TryFind(_dreamTorches, obj.ObjectPath, out DreamTorch? dreamTorch) && dreamTorch != null)
                        {
                            bool targetLit = obj.StateValue == 1;
                            if (dreamTorch.IsLit() != targetLit)
                            {
                                _suppressBlowOutAudio = true;
                                try { dreamTorch.SetLit(targetLit); }
                                finally { _suppressBlowOutAudio = false; }
                            }
                        }
                        break;

                    case WorldObjectKind.OldDreamCandle:
                        if (TryFind(_oldDreamCandles, obj.ObjectPath, out OldDreamCandle? oldCandle) && oldCandle != null)
                        {
                            bool targetLit = obj.StateValue == 1;
                            bool curLit = OldCandleLitField != null && (bool)OldCandleLitField.GetValue(oldCandle);
                            if (curLit != targetLit)
                            {
                                OldCandleLitField?.SetValue(oldCandle, targetLit);
                                if (OldCandleObjectsField?.GetValue(oldCandle) is GameObject visObj)
                                    visObj.SetActive(targetLit);
                                if (OldCandleMainLightField?.GetValue(oldCandle) is OWLightController mainLight)
                                {
                                    if (obj.Immediate) mainLight.SetIntensity(targetLit ? 1f : 0f);
                                    else mainLight.FadeTo(targetLit ? 1f : 0f, 0.5f);
                                }
                                if (OldCandleLinkedLightsField?.GetValue(oldCandle) is OWLightController[] linkedLights)
                                {
                                    for (int li = 0; li < linkedLights.Length; li++)
                                    {
                                        if (linkedLights[li] == null) continue;
                                        if (obj.Immediate) linkedLights[li].SetIntensity(targetLit ? 1f : 0f);
                                        else linkedLights[li].FadeTo(targetLit ? 1f : 0f, 0.5f);
                                    }
                                }
                                object? psObj = OldCandleParticlesField?.GetValue(oldCandle);
                                if (psObj != null)
                                {
                                    if (targetLit) OldCandleParticlesPlayMethod?.Invoke(psObj, null);
                                    else OldCandleParticlesStopMethod?.Invoke(psObj, null);
                                }
                                if (OldCandleLensFlareField?.GetValue(oldCandle) is LensFlare lf)
                                    lf.enabled = targetLit;
                                if (OldCandleAudioVolField?.GetValue(oldCandle) is EffectVolume audioVol)
                                    audioVol.SetVolumeActivation(targetLit);
                                if (OldCandleInteractField?.GetValue(oldCandle) is InteractReceiver ir)
                                {
                                    if (targetLit) ir.EnableInteraction();
                                    else ir.DisableInteraction();
                                }
                                if (OldCandleLitEventField?.GetValue(oldCandle) is OWEvent litEv)
                                    litEv.Invoke();
                                OldCandleUpdatePromptMethod?.Invoke(oldCandle, null);
                            }
                        }
                        break;

                    case WorldObjectKind.HauntedCandle:
                        if (TryFind(_hauntedCandles, obj.ObjectPath, out HauntedCandle? hauntedCandle) && hauntedCandle != null)
                        {
                            bool targetLit = obj.StateValue == 1;
                            if (hauntedCandle.IsLit() != targetLit)
                            {
                                _suppressBlowOutAudio = true;
                                try { hauntedCandle.Lit(targetLit); }
                                finally { _suppressBlowOutAudio = false; }
                            }
                            if (obj.Immediate)
                            {
                                if (HauntedCandleObjectsField?.GetValue(hauntedCandle) is GameObject visObj)
                                    visObj.SetActive(targetLit);
                                if (HauntedCandleLightsField?.GetValue(hauntedCandle) is List<NomaiLamp> lamps)
                                {
                                    for (int li = 0; li < lamps.Count; li++)
                                    {
                                        if (lamps[li] != null)
                                            lamps[li].FadeTo(targetLit ? 1f : 0f, 0f);
                                    }
                                }
                                if (HauntedCandleLitEventField?.GetValue(hauntedCandle) is OWEvent litEv)
                                    litEv.Invoke();
                                HauntedCandleLastFadeField?.SetValue(hauntedCandle, Time.time);
                                hauntedCandle.enabled = false;
                            }
                        }
                        break;

                    case WorldObjectKind.NomaiGateway:
                        if (TryFind(_nomaiGateways, obj.ObjectPath, out NomaiGateway? gateway) && gateway != null)
                        {
                            bool curOpen = NomaiGatewayOpenField != null && (bool)NomaiGatewayOpenField.GetValue(gateway);
                            if (obj.StateValue == 1 && !curOpen)
                                NomaiGatewayOpenMethod?.Invoke(gateway, new object?[] { null });
                            else if (obj.StateValue == 0 && curOpen)
                                NomaiGatewayCloseMethod?.Invoke(gateway, new object?[] { null });
                        }
                        break;

                    case WorldObjectKind.Sarcophagus:
                        if (TryFind(_sarcophagi, obj.ObjectPath, out SarcophagusController? sarco) && sarco != null)
                        {
                            bool curOpen = SarcophagusIsOpenField != null && (bool)SarcophagusIsOpenField.GetValue(sarco);
                            bool curSlightly = SarcophagusSlightlyOpenField != null && (bool)SarcophagusSlightlyOpenField.GetValue(sarco);
                            if (!curOpen)
                            {
                                SarcophagusAttemptOpenField?.SetValue(sarco, false);
                                if (obj.StateValue == 1 && !curSlightly)
                                {
                                    SarcophagusSlightlyOpenField?.SetValue(sarco, true);
                                    if (SarcophagusAnimField?.GetValue(sarco) is Animation anim)
                                    {
                                        anim.Play("Sarcophagus_OpenFail_1");
                                        if (obj.Immediate && anim["Sarcophagus_OpenFail_1"] is AnimationState st)
                                        {
                                            st.normalizedTime = 1f;
                                            anim.Sample();
                                        }
                                    }
                                    if (SarcophagusMindProjField?.GetValue(sarco) is MindProjectorTrigger mindProj && !mindProj.IsActive())
                                        mindProj.SetProjectorActive(true);
                                    if (SarcophagusInteractField?.GetValue(sarco) is InteractReceiver ir)
                                        ir.EnableInteraction();
                                }
                                else if (obj.StateValue == 2)
                                {
                                    string clipName = curSlightly ? "Sarcophagus_Open_2" : "Sarcophagus_Open_1";
                                    SarcophagusSlightlyOpenField?.SetValue(sarco, true);
                                    SarcophagusIsOpenField?.SetValue(sarco, true);
                                    if (SarcophagusAnimField?.GetValue(sarco) is Animation anim)
                                    {
                                        anim.Play(clipName);
                                        if (obj.Immediate && anim[clipName] is AnimationState st)
                                        {
                                            st.normalizedTime = 1f;
                                            anim.Sample();
                                        }
                                    }
                                    if (SarcophagusMindProjField?.GetValue(sarco) is MindProjectorTrigger mindProj)
                                        mindProj.SetProjectorActive(false);
                                    if (SarcophagusQuietAudioField?.GetValue(sarco) is EffectVolume quietVol)
                                        quietVol.SetVolumeActivation(true);
                                    if (SarcophagusTunnelSwapField?.GetValue(sarco) is OWTriggerVolume swapVol)
                                        swapVol.SetTriggerActivation(true);
                                    if (SarcophagusTunnelEntryField?.GetValue(sarco) is OWTriggerVolume entryVol)
                                        entryVol.SetTriggerActivation(true);
                                    if (SarcophagusInteractField?.GetValue(sarco) is InteractReceiver ir)
                                        ir.EnableInteraction();
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.EclipseCode:
                        if (TryFind(_eclipseCodes, obj.ObjectPath, out EclipseCodeController3? codeCtrl) && codeCtrl != null)
                        {
                            var dials = EclipseCodeDialsField?.GetValue(codeCtrl) as RotaryDial[];
                            if (dials != null && dials.Length > 0)
                            {
                                int targetIdx = Mathf.Clamp(obj.StateValue, 0, dials.Length - 1);
                                int currIdx = EclipseCodeCurrentIdxField != null ? (int)EclipseCodeCurrentIdxField.GetValue(codeCtrl) : 0;
                                if (currIdx != targetIdx)
                                {
                                    EclipseCodeCurrentIdxField?.SetValue(codeCtrl, targetIdx);
                                    if (EclipseCodeSensorRootField?.GetValue(codeCtrl) is Transform rootTf && dials[targetIdx] != null)
                                        rootTf.position = dials[targetIdx].GetCenterTransform().position;
                                    if (!obj.Immediate && EclipseCodeGearField?.GetValue(codeCtrl) is GearInterfaceEffects gearFx)
                                    {
                                        float rot = targetIdx < currIdx ? -90f : 90f;
                                        gearFx.AddRotation(rot, 1f);
                                    }
                                }
                            }
                        }
                        break;

                    case WorldObjectKind.RotaryDial:
                        if (TryFind(_rotaryDials, obj.ObjectPath, out RotaryDial? dial) && dial != null)
                        {
                            int nbSymbols = RotaryDialNbSymbolsField != null ? Mathf.Max(1, (int)RotaryDialNbSymbolsField.GetValue(dial)) : 12;
                            int targetSym = ((obj.StateValue % nbSymbols) + nbSymbols) % nbSymbols;
                            if (dial.GetSymbolSelected() != targetSym)
                            {
                                RotaryDialSymbolField?.SetValue(dial, targetSym);
                                RotaryDialInstantRotateMethod?.Invoke(dial, null);
                            }
                        }
                        break;
                }
            });
        }

        private static Vector3 ComputeOrbDeactivatePosition(NomaiInterfaceOrb orb, NomaiInterfaceSlot slot)
        {
            float radius = NomaiSlotRadiusField != null ? (float)NomaiSlotRadiusField.GetValue(slot) : 0.35f;
            float exitRadius = NomaiSlotExitRadiusField != null ? (float)NomaiSlotExitRadiusField.GetValue(slot) : 0.45f;
            float minClearance = Mathf.Max(radius, exitRadius) + 0.2f;

            Vector3 slotPos = slot.transform.position;
            Vector3 candidate = slotPos + slot.transform.up * minClearance;

            if (NomaiOrbSlotsField?.GetValue(orb) is NomaiInterfaceSlot[] slots && slots.Length > 1)
            {
                Vector3 centroid = Vector3.zero;
                int count = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null)
                    {
                        centroid += slots[i].transform.position;
                        count++;
                    }
                }
                if (count > 1)
                {
                    centroid /= count;
                    Vector3 toCentroid = centroid - slotPos;
                    float distToCentroid = toCentroid.magnitude;
                    if (distToCentroid > minClearance + 0.05f)
                    {
                        candidate = slotPos + toCentroid.normalized * minClearance;
                    }
                    else
                    {
                        // Pick direction toward first other slot scaled safely outside exitRadius
                        for (int i = 0; i < slots.Length; i++)
                        {
                            var other = slots[i];
                            if (other != null && other != slot)
                            {
                                Vector3 diff = other.transform.position - slotPos;
                                if (diff.magnitude > minClearance * 2f)
                                {
                                    candidate = slotPos + diff.normalized * minClearance;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            bool freezeZ = NomaiOrbFreezeZField != null && (bool)NomaiOrbFreezeZField.GetValue(orb);
            if (freezeZ && NomaiOrbBodyField?.GetValue(orb) is OWRigidbody orbBody)
            {
                Transform origParent = orbBody.GetOrigParent();
                if (origParent != null && NomaiOrbOrigZField != null)
                {
                    Vector3 localPos = origParent.InverseTransformPoint(candidate);
                    localPos.z = (float)NomaiOrbOrigZField.GetValue(orb);
                    candidate = origParent.TransformPoint(localPos);
                }
            }

            return candidate;
        }

        private static GameObject FindRaftDetectorObject(RaftController raft)
        {
            foreach (var tf in raft.GetComponentsInChildren<Transform>(true))
            {
                if (tf != null && tf.gameObject.CompareTag("RaftDetector"))
                    return tf.gameObject;
            }
            return raft.gameObject;
        }

        public static void ApplyItemSocketSync(ItemSocketSyncPacket sync)
        {
            if (sync == null || string.IsNullOrEmpty(sync.SocketPath))
                return;

            _knownSocketStates[sync.SocketPath] = sync;

            if (!_cachesBuilt)
                RebuildWorldCaches();

            RunSuppressed(() =>
            {
                if (TryFind(_itemSockets, sync.SocketPath, out OWItemSocket? socket) && socket != null)
                {
                    if (sync.IsSocketed)
                    {
                        if (!string.IsNullOrEmpty(sync.ItemPath) && TryFind(_items, sync.ItemPath, out OWItem? item) && item != null)
                        {
                            if (socket.GetSocketedItem() != item)
                            {
                                // Detach item from any prior socket so PlaceIntoSocket doesn't leave two sockets occupied
                                foreach (var otherSocket in _itemSockets.Values)
                                {
                                    if (otherSocket != null && otherSocket != socket && otherSocket.GetSocketedItem() == item)
                                        otherSocket.RemoveFromSocket();
                                }
                                if (socket.IsSocketOccupied())
                                    socket.RemoveFromSocket();
                                socket.PlaceIntoSocket(item);
                            }
                        }
                    }
                    else
                    {
                        if (socket.IsSocketOccupied())
                        {
                            socket.RemoveFromSocket();
                        }
                    }
                }
            });
        }

        private static void EnsureRaftUnsuspendedAndActive(RaftController raft)
        {
            if (raft == null)
                return;

            RaftUnsuspendMethod?.Invoke(raft, null);
            OWRigidbody? body = raft.GetBody();
            if (body != null && body.IsSuspended())
            {
                OWRigidbodyUnsuspendImmediateMethod?.Invoke(body, new object[] { false });
            }

            var forceApplier = (RaftForceApplierField?.GetValue(raft) as ForceApplier) ?? raft.GetComponent<ForceApplier>();
            if (forceApplier != null)
            {
                forceApplier.SetApplyForces(true);
                forceApplier.SetApplyFluids(true);
            }

            EnsureRaftVisible(raft);
        }

        private static void EnsureRaftVisible(RaftController raft)
        {
            if (raft == null)
                return;

            var rwc = Locator.GetRingWorldController();
            if ((rwc == null || !rwc.isPlayerInside) && !PlayerState.InCloakingField() && !PlayerState.InDreamWorld())
                return;

            foreach (var owr in raft.GetComponentsInChildren<OWRenderer>(true))
            {
                if (owr != null)
                {
                    owr.SetActivation(true);
                    owr.SetLODActivation(true);
                }
            }
            foreach (var owc in raft.GetComponentsInChildren<OWCollider>(true))
            {
                if (owc != null && owc.GetCollider() != null && !owc.GetCollider().enabled)
                {
                    owc.SetActivation(true);
                }
            }
        }

        public static bool TryGetLocalPlayerRaft(out RaftController? matchedRaft, out Vector3 raftLocalPos)
        {
            matchedRaft = null;
            raftLocalPos = Vector3.zero;
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (playerBody == null)
                return false;

            PlayerCharacterController? pcc = Locator.GetPlayerController();
            Vector3 playerPos = playerBody.GetPosition();
            float bestDistSq = float.MaxValue;

            foreach (var raft in GetActiveRafts())
            {
                if (raft == null || !raft.gameObject.activeInHierarchy || raft.IsDockingOrDocked())
                    continue;

                if (RaftMovingToTargetField != null && (bool)RaftMovingToTargetField.GetValue(raft))
                    continue;

                OWRigidbody? rBody = raft.GetBody();
                if (rBody == null || rBody.IsSuspended())
                    continue;

                Vector3 lp = raft.transform.InverseTransformPoint(playerPos);
                bool groundedOnRaft = (pcc != null && pcc.GetGroundBody() == rBody) || raft.IsPlayerRiding(false);
                bool onDeck = Mathf.Abs(lp.x) < 2.85f && Mathf.Abs(lp.z) < 2.85f && lp.y >= -0.4f && lp.y <= 3.4f;
                bool riding = groundedOnRaft || onDeck;
                if (riding)
                {
                    float dSq = lp.x * lp.x + lp.z * lp.z;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        matchedRaft = raft;
                        raftLocalPos = lp;
                    }
                }
            }

            return matchedRaft != null;
        }

        public static bool TryGetLocalPlayerDreamRaft(out DreamRaftController? matchedRaft, out Vector3 raftLocalPos)
        {
            matchedRaft = null;
            raftLocalPos = Vector3.zero;
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (playerBody == null)
                return false;

            PlayerCharacterController? pcc = Locator.GetPlayerController();
            Vector3 playerPos = playerBody.GetPosition();
            float bestDistSq = float.MaxValue;

            foreach (var dRaft in GetActiveDreamRafts())
            {
                if (dRaft == null || !dRaft.gameObject.activeInHierarchy)
                    continue;

                OWRigidbody? rBody = GetDreamRaftBody(dRaft);
                if (rBody == null || rBody.IsSuspended())
                    continue;

                Vector3 lp = dRaft.transform.InverseTransformPoint(playerPos);
                bool groundedOnRaft = pcc != null && pcc.GetGroundBody() == rBody;
                bool onDeck = Mathf.Abs(lp.x) < 2.85f && Mathf.Abs(lp.z) < 2.85f && lp.y >= -0.6f && lp.y <= 3.4f;
                if (groundedOnRaft || onDeck)
                {
                    float dSq = lp.x * lp.x + lp.z * lp.z;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        matchedRaft = dRaft;
                        raftLocalPos = lp;
                    }
                }
            }

            return matchedRaft != null;
        }

        private static bool ShouldLocalPlayerOwnRaftPhysics(Vector3 raftPos, string raftPath, bool localRiding, bool localDrivingWithLight)
        {
            if (!localRiding && !localDrivingWithLight)
            {
                _localOwnedRaftPaths.Remove(raftPath);
                return false;
            }

            bool anyRemoteOnRaft = false;
            uint minRemoteOnRaftId = uint.MaxValue;
            bool anyRemoteLitOnRaft = false;
            uint minRemoteLitId = uint.MaxValue;

            var proxies = RemotePlayerProxy.ActiveProxies;
            if (proxies != null)
            {
                for (int i = 0; i < proxies.Count; i++)
                {
                    var p = proxies[i];
                    if (p == null || p.IsDead || p.IsInShip || p.IsAtFlightConsole || p.IsPassengerOnShip)
                        continue;

                    if (!p.TryGetPlayerWorldLocation(out Vector3 pWorldPos, out _, out _))
                        continue;

                    float distSq = (pWorldPos - raftPos).sqrMagnitude;
                    bool closeToRaft = distSq <= 196f; // within 14m (covers fast moving river/dream rafts)
                    if (!p.IsOnRaft && distSq > 25f)
                        continue;
                    if (!closeToRaft)
                        continue;

                    anyRemoteOnRaft = true;
                    if (p.PlayerId < minRemoteOnRaftId)
                        minRemoteOnRaftId = p.PlayerId;

                    if (p.FlashlightOn || p.LanternFocused)
                    {
                        anyRemoteLitOnRaft = true;
                        if (p.PlayerId < minRemoteLitId)
                            minRemoteLitId = p.PlayerId;
                    }
                }
            }

            bool wasLocalOwned = _localOwnedRaftPaths.Contains(raftPath);
            bool hasFreshRemoteSync = _remoteRaftStates.TryGetValue(raftPath, out var st) &&
                (Time.unscaledTime - st.LastReceiveTime < RemoteRaftSyncTimeout);

            bool owns;
            if (localDrivingWithLight)
            {
                owns = !anyRemoteLitOnRaft || LocalPlayerId == 0 || LocalPlayerId <= minRemoteLitId;
            }
            else if (anyRemoteLitOnRaft)
            {
                owns = false;
            }
            else if (anyRemoteOnRaft)
            {
                if (wasLocalOwned && (!hasFreshRemoteSync || LocalPlayerId < minRemoteOnRaftId))
                    owns = true;
                else if (hasFreshRemoteSync)
                    owns = false;
                else
                    owns = LocalPlayerId != 0 && LocalPlayerId < minRemoteOnRaftId;
            }
            else if (hasFreshRemoteSync && !wasLocalOwned)
            {
                // Avoid fighting an active remote owner on minor proxy flag/position lag
                owns = false;
            }
            else
            {
                owns = true;
            }

            if (owns)
                _localOwnedRaftPaths.Add(raftPath);
            else
                _localOwnedRaftPaths.Remove(raftPath);

            return owns;
        }

        public static bool IsLocalPlayerActivelyDrivingRaft(RaftController raft, string raftPath)
        {
            if (raft == null || raft.IsDockingOrDocked())
                return false;

            if (RaftMovingToTargetField != null && (bool)RaftMovingToTargetField.GetValue(raft))
                return false;

            OWRigidbody? rBody = raft.GetBody();
            if (rBody == null || rBody.IsSuspended())
                return false;

            bool riding = raft.IsPlayerRiding(false) || (TryGetLocalPlayerRaft(out var r, out _) && r == raft);
            bool localDrivingWithLight = false;
            var sensors = RaftLightSensorsField?.GetValue(raft) as LightSensor[];
            if (sensors != null)
            {
                bool flashOn = PlayerState.IsFlashlightOn();
                var heldLantern = Locator.GetPlayerTransform()?.GetComponentInChildren<DreamLanternController>(false);
                for (int i = 0; i < sensors.Length; i++)
                {
                    var sensor = sensors[i];
                    if (sensor == null || !sensor.IsIlluminated())
                        continue;

                    if (heldLantern != null && sensor.IsIlluminatedByLantern(heldLantern))
                    {
                        localDrivingWithLight = true;
                        break;
                    }

                    if (flashOn && _nativeSensorIlluminatedTime.TryGetValue(sensor.GetInstanceID(), out float nativeTime) &&
                        (Time.unscaledTime - nativeTime) < 0.25f)
                    {
                        localDrivingWithLight = true;
                        break;
                    }
                }
            }

            return ShouldLocalPlayerOwnRaftPhysics(raft.transform.position, raftPath, riding, localDrivingWithLight);
        }

        public static bool IsLocalPlayerActivelyDrivingDreamRaft(DreamRaftController dRaft, string raftPath)
        {
            if (dRaft == null || !dRaft.gameObject.activeInHierarchy)
                return false;

            OWRigidbody? rBody = GetDreamRaftBody(dRaft);
            if (rBody == null || rBody.IsSuspended())
                return false;

            bool riding = TryGetLocalPlayerDreamRaft(out var dr, out _) && dr == dRaft;
            bool localDrivingWithLight = false;
            if (DreamRaftTurboSensorField?.GetValue(dRaft) is LightSensor turboSensor && turboSensor != null && turboSensor.IsIlluminated())
            {
                var heldLantern = Locator.GetDreamWorldController()?.GetPlayerLantern()?.GetLanternController()
                    ?? Locator.GetPlayerTransform()?.GetComponentInChildren<DreamLanternController>(false);
                if (heldLantern != null && turboSensor.IsIlluminatedByLantern(heldLantern))
                    localDrivingWithLight = true;
                else if (_nativeSensorIlluminatedTime.TryGetValue(turboSensor.GetInstanceID(), out float nativeTime) &&
                         (Time.unscaledTime - nativeTime) < 0.25f)
                    localDrivingWithLight = true;
            }

            return ShouldLocalPlayerOwnRaftPhysics(dRaft.transform.position, raftPath, riding, localDrivingWithLight);
        }

        public static void ApplyRaftSync(RaftSyncPacket sync)
        {
            if (sync == null || string.IsNullOrEmpty(sync.RaftPath))
                return;

            if (!_cachesBuilt)
                RebuildWorldCaches();

            if (!_remoteRaftStates.TryGetValue(sync.RaftPath, out var state))
            {
                state = new RemoteRaftState();
                _remoteRaftStates[sync.RaftPath] = state;
            }

            state.Packet = sync;
            state.LastReceiveTime = Time.unscaledTime;
        }

        public static void UpdateRemoteRafts(float dt)
        {
            if (_remoteRaftStates.Count == 0 || !_cachesBuilt)
                return;

            OWRigidbody? playerBody = Locator.GetPlayerBody();
            PlayerCharacterController? pcc = Locator.GetPlayerController();

            foreach (var kvp in _remoteRaftStates)
            {
                if (TryFind(_rafts, kvp.Key, out RaftController? raft) && raft != null)
                {
                    OWRigidbody? body = raft.GetBody();
                    var forceApplier = (RaftForceApplierField?.GetValue(raft) as ForceApplier) ?? raft.GetComponent<ForceApplier>();
                    bool movingToTarget = RaftMovingToTargetField != null && (bool)RaftMovingToTargetField.GetValue(raft);
                    bool isDriving = IsLocalPlayerActivelyDrivingRaft(raft, kvp.Key);
                    UpdateSingleRemoteRaft(
                        kvp.Key, kvp.Value, body, forceApplier,
                        movingToTarget, raft.IsPlayerRiding(false), isDriving,
                        raft, playerBody, pcc, dt);
                    continue;
                }

                if (TryFind(_dreamRafts, kvp.Key, out DreamRaftController? dRaft) && dRaft != null)
                {
                    OWRigidbody? body = GetDreamRaftBody(dRaft);
                    var forceApplier = dRaft.GetComponent<ForceApplier>() ?? dRaft.GetComponentInChildren<ForceApplier>();
                    bool isDriving = IsLocalPlayerActivelyDrivingDreamRaft(dRaft, kvp.Key);
                    UpdateSingleRemoteRaft(
                        kvp.Key, kvp.Value, body, forceApplier,
                        false, false, isDriving,
                        null, playerBody, pcc, dt);
                }
            }
        }

        private static void UpdateSingleRemoteRaft(
            string raftKey,
            RemoteRaftState state,
            OWRigidbody? body,
            ForceApplier? forceApplier,
            bool movingToTarget,
            bool isPlayerRidingNative,
            bool isLocalDriving,
            RaftController? ringRaft,
            OWRigidbody? playerBody,
            PlayerCharacterController? pcc,
            float dt)
        {
            void RestoreLocalRaftForces()
            {
                if (body != null)
                    _remotelyDrivenRaftBodies.Remove(body.GetInstanceID());
                if (state.ForcesDisabled)
                {
                    if (forceApplier != null)
                    {
                        forceApplier.SetApplyForces(true);
                        forceApplier.SetApplyFluids(true);
                    }
                    state.ForcesDisabled = false;
                }
            }

            if (Time.unscaledTime - state.LastReceiveTime > RemoteRaftSyncTimeout || movingToTarget || isLocalDriving)
            {
                RestoreLocalRaftForces();
                return;
            }

            if (body == null)
                return;

            var refBody = AstroSyncHelper.ResolveReference(state.Packet.RefBodyId);
            if (refBody == null)
            {
                RestoreLocalRaftForces();
                return;
            }

            Vector3 lp = new Vector3(state.Packet.Position.X, state.Packet.Position.Y, state.Packet.Position.Z);
            Quaternion lr = new Quaternion(state.Packet.Rotation.X, state.Packet.Rotation.Y, state.Packet.Rotation.Z, state.Packet.Rotation.W);
            if (lr.x == 0f && lr.y == 0f && lr.z == 0f && lr.w == 0f)
                lr = Quaternion.identity;
            Vector3 lv = new Vector3(state.Packet.Velocity.X, state.Packet.Velocity.Y, state.Packet.Velocity.Z);

            float ts = Time.timeScale <= 0.001f ? 0f : Mathf.Max(Time.timeScale, 0f);
            float age = Mathf.Clamp(Time.unscaledTime - state.LastReceiveTime, 0f, 0.10f) * ts;
            Vector3 extrapolatedLocalPos = lp + lv * age;
            if (!AstroSyncHelper.TryToWorld(state.Packet.RefBodyId, extrapolatedLocalPos, lr, out Vector3 targetPos, out Quaternion worldRot))
            {
                RestoreLocalRaftForces();
                return;
            }

            Vector3 worldVel = AstroSyncHelper.ToWorldVelocityAtPoint(refBody, lv, targetPos);

            if (ringRaft != null && ringRaft.IsDockingOrDocked())
            {
                var dock = RaftControllerDockField?.GetValue(ringRaft) as MonoBehaviour;
                if (dock != null)
                {
                    int dockState = RaftCarrierStateField != null ? Convert.ToInt32(RaftCarrierStateField.GetValue(dock)) : -1;
                    if (dockState == 5)
                    {
                        RestoreLocalRaftForces();
                        return;
                    }

                    if ((targetPos - body.GetPosition()).sqrMagnitude > 1.0f)
                    {
                        RaftDockUndockAfterDelayMethod?.Invoke(dock, null);
                        EnsureRaftUnsuspendedAndActive(ringRaft);
                    }
                }
                else if ((targetPos - body.GetPosition()).sqrMagnitude > 1.0f)
                {
                    ringRaft.Undock();
                    EnsureRaftUnsuspendedAndActive(ringRaft);
                }
            }

            if (ringRaft != null)
            {
                if (body.IsSuspended())
                    EnsureRaftUnsuspendedAndActive(ringRaft);
                else
                    EnsureRaftVisible(ringRaft);
            }
            else if (body.IsSuspended())
            {
                OWRigidbodyUnsuspendImmediateMethod?.Invoke(body, new object[] { false });
            }

            int bodyId = body.GetInstanceID();
            _remotelyDrivenRaftBodies.Add(bodyId);
            _recentlySyncedRaftBodies[bodyId] = Time.unscaledTime;
            if (forceApplier != null)
            {
                if (forceApplier.GetApplyForces())
                    forceApplier.SetApplyForces(false);
                if (forceApplier.GetApplyFluids())
                    forceApplier.SetApplyFluids(false);
                state.ForcesDisabled = true;
            }

            bool playerOnRaft = false;
            bool playerBoardingNearby = false;
            if (playerBody != null && !PlayerState.IsAttached())
            {
                Vector3 playerPos = playerBody.GetPosition();
                Vector3 localPlayerOffset = body.transform.InverseTransformPoint(playerPos);
                bool inDeckBox = Mathf.Abs(localPlayerOffset.x) < 2.95f &&
                    Mathf.Abs(localPlayerOffset.z) < 2.95f &&
                    localPlayerOffset.y >= -0.6f &&
                    localPlayerOffset.y <= 3.6f;
                OWRigidbody? groundBody = pcc != null ? pcc.GetGroundBody() : null;
                bool groundedElsewhere = groundBody != null && groundBody != body;
                playerOnRaft = isPlayerRidingNative ||
                    groundBody == body ||
                    (!groundedElsewhere && inDeckBox);
                playerBoardingNearby = playerOnRaft ||
                    (Mathf.Abs(localPlayerOffset.x) < 4.5f && Mathf.Abs(localPlayerOffset.z) < 4.5f && localPlayerOffset.y >= -1.6f && localPlayerOffset.y <= 4.5f);
                if (playerBoardingNearby)
                    _lastRemoteRaftCarryTime = Time.unscaledTime;
            }

            Vector3 prevPos = body.GetPosition();
            Quaternion prevRot = body.GetRotation();
            Vector3 posErr = targetPos - prevPos;
            float distSq = posErr.sqrMagnitude;

            // Only teleport when genuinely far desynced (> 5m); otherwise track gently via
            // PhysX velocity + angular velocity so colliders never fling or punch a boarding/standing player.
            if (distSq > 25f)
            {
                Vector3 relPos = Vector3.zero;
                Quaternion relRot = Quaternion.identity;
                if (playerOnRaft && playerBody != null)
                {
                    relPos = body.transform.InverseTransformPoint(playerBody.GetPosition());
                    relRot = Quaternion.Inverse(prevRot) * playerBody.GetRotation();
                }

                body.SetPosition(targetPos);
                body.SetRotation(worldRot);
                body.SetVelocity(worldVel);
                body.SetAngularVelocity(Vector3.zero);
                OWRigidbodyCurrentAngVelField?.SetValue(body, Vector3.zero);
                Physics.SyncTransforms();

                if (playerOnRaft && playerBody != null)
                {
                    Vector3 newPlayerPos = body.transform.TransformPoint(relPos);
                    playerBody.SetPosition(newPlayerPos);
                    playerBody.SetRotation(body.transform.rotation * relRot);
                    playerBody.SetVelocity(worldVel);
                    Physics.SyncTransforms();
                }
                return;
            }

            float followTau = Mathf.Max(dt * 8f, 0.16f);
            Vector3 velCorrection = Vector3.ClampMagnitude(posErr / followTau, 2.5f);
            Vector3 desiredVel = worldVel + velCorrection;

            Quaternion deltaRot = worldRot * Quaternion.Inverse(prevRot);
            deltaRot.ToAngleAxis(out float angleDeg, out Vector3 axis);
            if (angleDeg > 180f) angleDeg -= 360f;
            Vector3 angCorrection = Vector3.zero;
            if (axis.sqrMagnitude > 0.0001f && Mathf.Abs(angleDeg) > 0.05f)
            {
                float angSpeed = Mathf.Clamp(angleDeg * Mathf.Deg2Rad / followTau, -1.5f, 1.5f);
                angCorrection = axis.normalized * angSpeed;
            }

            OWRigidbody? anchorOwRb = refBody.GetOWRigidbody();
            Vector3 anchorAngVel = anchorOwRb != null ? anchorOwRb.GetAngularVelocity() : Vector3.zero;
            Vector3 desiredAngVel = anchorAngVel + angCorrection;

            body.SetVelocity(desiredVel);
            body.SetAngularVelocity(desiredAngVel);
            // OWRigidbody.SetAngularVelocity only sets Unity Rigidbody.angularVelocity without updating
            // _currentAngularVelocity, so update it immediately for GetPointVelocity / PlayerCharacterController.
            OWRigidbodyCurrentAngVelField?.SetValue(body, desiredAngVel);

            // Clamp abnormal PhysX depenetration/rail impulse spikes if a boarding or standing player gets launched.
            OWRigidbody? clampGround = pcc != null ? pcc.GetGroundBody() : null;
            if ((playerOnRaft || (playerBoardingNearby && (clampGround == null || clampGround == body || isPlayerRidingNative))) &&
                playerBody != null && !PlayerState.IsAttached())
            {
                Vector3 up = body.transform.up;
                Vector3 relVel = playerBody.GetVelocity() - desiredVel;
                float upRel = Vector3.Dot(relVel, up);
                Vector3 horzRel = relVel - up * upRel;
                bool jetpacking = PlayerState.IsWearingSuit() && OWInput.IsPressed(InputLibrary.thrustUp);
                bool jumping = OWInput.IsPressed(InputLibrary.jump);
                if (!jetpacking && !jumping && (upRel > 4.5f || horzRel.sqrMagnitude > 49f))
                {
                    Vector3 clampedHorz = Vector3.ClampMagnitude(horzRel, 5.5f);
                    float clampedUp = Mathf.Clamp(upRel, -5.0f, 3.0f);
                    playerBody.SetVelocity(desiredVel + clampedHorz + up * clampedUp);
                }
            }
        }

        public static void PostNotification(string text, float duration = 4f)
        {
            try
            {
                NotificationManager.SharedInstance?.PostNotification(
                    new NotificationData(NotificationTarget.Player, text, duration, true),
                    false);
            }
            catch { }
        }

        private static void HandleSlotActivated(NomaiInterfaceSlot slot)
        {
            if (SuppressNetworkSend || slot == null || !slot.gameObject.scene.IsValid())
                return;

            NomaiInterfaceOrb? orb = slot.GetOccupyingInterfaceOrb();
            if (orb == null)
                return;

            EmitWorldChange(new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.NomaiSlot,
                ObjectPath = GetTransformPath(slot.transform),
                TargetPath = GetTransformPath(orb.transform),
                StateValue = 1,
                Immediate = false
            });
        }

        private static void HandleSlotDeactivated(NomaiInterfaceSlot slot)
        {
            if (SuppressNetworkSend || slot == null || !slot.gameObject.scene.IsValid())
                return;

            EmitWorldChange(new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.NomaiSlot,
                ObjectPath = GetTransformPath(slot.transform),
                StateValue = 0,
                Immediate = false
            });
        }

        private static void HandleGhostDoorOpen()
        {
            // Fallback handled by individual sender if needed or via patched event
        }

        private static void HandleGhostDoorClose()
        {
        }

        // ── Harmony Patches ────────────────────────────────────────────────────

        private static bool IsRaftBodyProtectedFromImpact(OWRigidbody? owRb)
        {
            if (owRb == null)
                return false;
            int id = owRb.GetInstanceID();
            if (_remotelyDrivenRaftBodies.Contains(id))
                return true;
            return _recentlySyncedRaftBodies.TryGetValue(id, out float syncTime) &&
                (Time.unscaledTime - syncTime < 2.0f);
        }

        private static bool IsPlayerProtectedForRaftPhysics()
        {
            if (Time.unscaledTime - _lastRemoteRaftCarryTime < 1.75f)
                return true;

            var pcc = Locator.GetPlayerController();
            if (pcc != null && IsRaftBodyProtectedFromImpact(pcc.GetGroundBody()))
                return true;

            // Cover the first physics tick before UpdateRemoteRafts runs if player just stepped onto/near a synced raft.
            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (playerBody != null && (_remotelyDrivenRaftBodies.Count > 0 || _recentlySyncedRaftBodies.Count > 0))
            {
                Vector3 pPos = playerBody.GetPosition();
                foreach (var raft in _rafts.Values)
                {
                    if (raft == null || !raft.gameObject.activeInHierarchy)
                        continue;
                    OWRigidbody? rb = raft.GetBody();
                    if (rb != null && IsRaftBodyProtectedFromImpact(rb) && (rb.GetPosition() - pPos).sqrMagnitude <= 20.25f)
                        return true;
                }
                foreach (var dRaft in _dreamRafts.Values)
                {
                    if (dRaft == null || !dRaft.gameObject.activeInHierarchy)
                        continue;
                    OWRigidbody? rb = GetDreamRaftBody(dRaft);
                    if (rb != null && IsRaftBodyProtectedFromImpact(rb) && (rb.GetPosition() - pPos).sqrMagnitude <= 20.25f)
                        return true;
                }
            }

            return false;
        }

        private static bool IsImpactDataFromProtectedRaft(ImpactData? impact)
        {
            if (impact == null)
                return false;
            if (IsRaftBodyProtectedFromImpact(impact.otherBody))
                return true;
            Rigidbody? otherRb = impact.otherCollider?.attachedRigidbody;
            if (otherRb != null)
            {
                OWRigidbody? otherOwRb = otherRb.GetComponent<OWRigidbody>() ?? otherRb.GetComponentInParent<OWRigidbody>();
                if (IsRaftBodyProtectedFromImpact(otherOwRb))
                    return true;
            }
            return false;
        }

        private static bool ShouldSuppressRemoteRaftImpact(ImpactSensor? sensor, Collision? collision)
        {
            Transform? playerTf = Locator.GetPlayerTransform();
            bool isPlayerSensor = sensor != null && playerTf != null &&
                (sensor.transform == playerTf || sensor.transform.IsChildOf(playerTf));
            if (!isPlayerSensor)
                return false;

            if (IsPlayerProtectedForRaftPhysics())
                return true;

            if (collision != null)
            {
                Rigidbody? otherRb = collision.rigidbody != null ? collision.rigidbody : collision.collider?.attachedRigidbody;
                if (otherRb != null)
                {
                    OWRigidbody? otherOwRb = otherRb.GetComponent<OWRigidbody>() ?? otherRb.GetComponentInParent<OWRigidbody>();
                    if (IsRaftBodyProtectedFromImpact(otherOwRb))
                        return true;
                }
            }

            return false;
        }

        private static bool IsPlayerProtectedForShipPhysics()
        {
            if (IsBuckledToSharedShip)
                return true;
            if (IsRemotePlayerPilotingShip && !PlayerState.AtFlightConsole() && PlayerState.IsInsideShip())
                return true;
            return false;
        }

        [HarmonyPatch(typeof(ImpactSensor), "OnCollisionEnter")]
        private static class ImpactSensorCollisionPatch
        {
            private static bool Prefix(ImpactSensor __instance, Collision collision)
            {
                if (_warpInvincibleTimer > 0f)
                    return false;
                if ((_shipForcesDisabled && IsRemotePlayerPilotingShip && !PlayerState.AtFlightConsole()) || IsPlayerProtectedForShipPhysics())
                {
                    if (PlayerState.IsInsideShip() || IsBuckledToSharedShip)
                        return false;
                    OWRigidbody? shipBody = Locator.GetShipBody();
                    if (shipBody != null && __instance != null && __instance.transform.IsChildOf(shipBody.transform))
                        return false;
                }
                if (ShouldSuppressRemoteRaftImpact(__instance, collision))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(HighSpeedImpactSensor), "FixedUpdate")]
        private static class HighSpeedImpactSensorFixedUpdatePatch
        {
            private static bool Prefix(HighSpeedImpactSensor __instance)
            {
                if (__instance == null || HighSpeedSensorIsPlayerField == null)
                    return true;
                if (!(bool)HighSpeedSensorIsPlayerField.GetValue(__instance))
                    return true;

                if (_warpInvincibleTimer > 0f || IsPlayerProtectedForRaftPhysics() || IsPlayerProtectedForShipPhysics())
                {
                    // Prevent a previously queued _dieNextUpdate from firing once the grace window expires.
                    HighSpeedSensorDieNextUpdateField?.SetValue(__instance, false);
                    return false;
                }

                return true;
            }
        }

        [HarmonyPatch(typeof(PlayerResources), "OnImpact")]
        private static class PlayerResourcesOnImpactPatch
        {
            private static bool Prefix(ImpactData impact)
            {
                if (_warpInvincibleTimer > 0f || IsPlayerProtectedForRaftPhysics() || IsPlayerProtectedForShipPhysics() || IsImpactDataFromProtectedRaft(impact))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(AlignPlayerWithForce), "OnImpact")]
        private static class AlignPlayerWithForceOnImpactPatch
        {
            private static bool Prefix(ImpactData impactData)
            {
                if (_warpInvincibleTimer > 0f || IsPlayerProtectedForRaftPhysics() || IsPlayerProtectedForShipPhysics() || IsImpactDataFromProtectedRaft(impactData))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(AlignPlayerWithForce), "BreakAlignment")]
        private static class AlignPlayerWithForceBreakAlignmentPatch
        {
            private static bool Prefix()
            {
                // Keep camera look & character turning unlocked while buckled as a passenger in Zero-G flight.
                if (IsBuckledToSharedShip)
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(DeathManager), nameof(DeathManager.KillPlayer))]
        private static class DeathManagerKillPatch
        {
            private static bool Prefix(DeathType deathType)
            {
                if (IsLocalSpectating || IsSharedLoopRestarting)
                    return false;
                if (_warpInvincibleTimer > 0f && (deathType == DeathType.Impact || deathType == DeathType.Default || deathType == DeathType.Crushed))
                    return false;
                if ((IsPlayerProtectedForRaftPhysics() || IsPlayerProtectedForShipPhysics()) &&
                    (deathType == DeathType.Impact || deathType == DeathType.Crushed))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(DeathManager), "FinishDeathSequence")]
        private static class DeathManagerFinishDeathSequencePatch
        {
            private static bool Prefix(DeathManager __instance)
            {
                if (__instance == null)
                    return true;
                if (ShouldInterceptSoloDeath != null && ShouldInterceptSoloDeath(__instance))
                {
                    DeathMgrIsDyingField?.SetValue(__instance, false);
                    DeathMgrIsDeadField?.SetValue(__instance, false);
                    __instance.enabled = false;
                    OnSoloDeathIntercepted?.Invoke();
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(ShipDamageController), "OnImpact")]
        private static class ShipDamageControllerOnImpactPatch
        {
            private static bool Prefix()
            {
                if (_shipInvincibleTimer > 0f)
                    return false;
                if (_shipForcesDisabled && IsRemotePlayerPilotingShip && !PlayerState.AtFlightConsole())
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(ShipHull), "ApplyImpact")]
        private static class ShipHullApplyImpactPatch
        {
            private static bool Prefix()
            {
                if (_shipInvincibleTimer > 0f)
                    return false;
                if (_shipForcesDisabled && IsRemotePlayerPilotingShip && !PlayerState.AtFlightConsole())
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(PlayerAttachPoint), "Start")]
        private static class PlayerAttachPointStartPatch
        {
            private static void Postfix(PlayerAttachPoint __instance)
            {
                // PlayerAttachPoint.Start() unconditionally sets enabled = false, which would break
                // an attach point added at runtime if AttachPlayer() was called before its first Start().
                if (__instance != null && __instance == _sharedShipAttachPoint && _isBuckledToShip)
                {
                    __instance.enabled = true;
                }
            }
        }

        [HarmonyPatch(typeof(OWRigidbody), nameof(OWRigidbody.AddLocalAcceleration), new[] { typeof(Vector3) })]
        private static class OWRigidbodyAddLocalAccelPatch
        {
            private static bool Prefix(OWRigidbody __instance)
            {
                if (__instance != null && _remotelyDrivenRaftBodies.Contains(__instance.GetInstanceID()))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(AlignToSurfaceFluidDetector), "ManagedFixedUpdate")]
        private static class AlignToSurfaceFluidDetectorFixedUpdatePatch
        {
            private static bool Prefix(AlignToSurfaceFluidDetector __instance)
            {
                if (__instance == null || FluidDetectorOwRbField == null)
                    return true;
                if (FluidDetectorOwRbField.GetValue(__instance) is OWRigidbody owRb &&
                    _remotelyDrivenRaftBodies.Contains(owRb.GetInstanceID()))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(DreamRaftController), "FixedUpdate")]
        private static class DreamRaftFixedUpdatePatch
        {
            private static bool Prefix(DreamRaftController __instance)
            {
                OWRigidbody? rBody = GetDreamRaftBody(__instance);
                if (rBody != null && _remotelyDrivenRaftBodies.Contains(rBody.GetInstanceID()))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(DreamWorldController), nameof(DreamWorldController.ExtinguishDreamRaft))]
        private static class DreamWorldExtinguishRaftPatch
        {
            private static bool Prefix(DreamWorldController __instance)
            {
                if (__instance == null || !PlayerState.InDreamWorld())
                    return true;

                try
                {
                    if (DreamWorldLastUsedRaftProjField?.GetValue(__instance) is DreamRaftProjector proj &&
                        DreamRaftProjField?.GetValue(proj) is GameObject projGo)
                    {
                        var dRaft = projGo.GetComponent<DreamRaftController>();
                        if (dRaft != null)
                        {
                            string raftPath = GetStableDreamRaftId(dRaft);
                            if (_remoteRaftStates.TryGetValue(raftPath, out var st) &&
                                (Time.unscaledTime - st.LastReceiveTime < RemoteRaftSyncTimeout))
                            {
                                return false;
                            }

                            Vector3 raftPos = dRaft.transform.position;
                            var proxies = RemotePlayerProxy.ActiveProxies;
                            for (int i = 0; i < proxies.Count; i++)
                            {
                                var p = proxies[i];
                                if (p != null && !p.IsDead && p.TryGetPlayerWorldLocation(out Vector3 pPos, out _, out _) &&
                                    (pPos - raftPos).sqrMagnitude < 225f)
                                {
                                    return false;
                                }
                            }
                        }
                    }
                }
                catch { }

                return true;
            }
        }

        [HarmonyPatch(typeof(PlayerCharacterController), "InitTumble")]
        private static class PlayerCharacterInitTumblePatch
        {
            private static bool Prefix()
            {
                if (_warpInvincibleTimer > 0f || IsPlayerProtectedForRaftPhysics())
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(ShipLogManager), nameof(ShipLogManager.RevealFact))]
        private static class ShipLogRevealPatch
        {
            private static void Postfix(string id, bool __result)
            {
                if (!SuppressNetworkSend && __result && !string.IsNullOrEmpty(id))
                    OnLocalFactRevealed?.Invoke(id);
            }
        }

        private static bool ShouldSuppressEchoSend(WorldObjectKind kind, string path, int state)
        {
            string key = BuildWorldKey(kind, path);
            float now = Time.unscaledTime;

            if (_recentRemoteApplyTimes.TryGetValue(key, out var applied) && applied.State == state && (now - applied.Time) < 0.35f)
                return true;

            if (_recentLocalSendTimes.TryGetValue(key, out var prev) && prev.State == state && (now - prev.Time) < 0.25f)
                return true;

            _recentLocalSendTimes[key] = (state, now);
            return false;
        }

        private static void EmitWorldChange(WorldObjectStatePacket pkt)
        {
            RecordWorldState(pkt);
            OnLocalWorldObjectChanged?.Invoke(pkt);
        }

        private static void NotifyDoor(AbstractDoor door, int state)
        {
            if (!SuppressNetworkSend && door != null && door.gameObject.scene.IsValid())
            {
                string path = GetTransformPath(door.transform);
                if (ShouldSuppressEchoSend(WorldObjectKind.Door, path, state))
                    return;

                EmitWorldChange(new WorldObjectStatePacket
                {
                    Kind = WorldObjectKind.Door,
                    ObjectPath = path,
                    StateValue = state
                });
            }
        }

        private static readonly Dictionary<string, (int State, float SentAt)> _lastNotifyObjectSent = new Dictionary<string, (int, float)>(StringComparer.Ordinal);

        private static void NotifyObject(Component comp, WorldObjectKind kind, int state)
        {
            if (!SuppressNetworkSend && comp != null && comp.gameObject.scene.IsValid())
            {
                string path = GetTransformPath(comp.transform);
                if (ShouldSuppressEchoSend(kind, path, state))
                    return;

                // Deduplicate rapid identical state emissions (e.g. GhostAirlock.OnRotate firing every frame)
                if (kind != WorldObjectKind.SlideProjector && kind != WorldObjectKind.EclipseCode)
                {
                    string key = ((int)kind).ToString() + ":" + path;
                    float now = Time.unscaledTime;
                    float dedupWindow = (kind == WorldObjectKind.Door && state == 2) ? 2.5f : 0.35f;
                    if (_lastNotifyObjectSent.TryGetValue(key, out var prev) &&
                        prev.State == state &&
                        now - prev.SentAt < dedupWindow)
                    {
                        return;
                    }
                    _lastNotifyObjectSent[key] = (state, now);
                }

                EmitWorldChange(new WorldObjectStatePacket
                {
                    Kind = kind,
                    ObjectPath = path,
                    StateValue = state
                });
            }
        }

        private static void NotifyRaftCarrierEntry(RaftCarrier instance, GameObject hitObj)
        {
            if (SuppressNetworkSend || instance == null || !instance.gameObject.scene.IsValid())
                return;
            if (hitObj == null || !hitObj.CompareTag("RaftDetector"))
                return;

            RaftController? raft = hitObj.GetComponentInParent<RaftController>();
            if (raft == null)
                return;

            EmitWorldChange(new WorldObjectStatePacket
            {
                Kind = WorldObjectKind.RaftCarrier,
                ObjectPath = GetTransformPath(instance.transform),
                TargetPath = GetStableRaftId(raft),
                StateValue = 1
            });
        }

        [HarmonyPatch(typeof(SlidingDoor), nameof(SlidingDoor.Open))]
        private static class SlidingDoorOpenPatch
        {
            private static void Postfix(SlidingDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(SlidingDoor), nameof(SlidingDoor.Close))]
        private static class SlidingDoorClosePatch
        {
            private static void Postfix(SlidingDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(RotatingDoor), nameof(RotatingDoor.Open))]
        private static class RotatingDoorOpenPatch
        {
            private static void Postfix(RotatingDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(RotatingDoor), nameof(RotatingDoor.Close))]
        private static class RotatingDoorClosePatch
        {
            private static void Postfix(RotatingDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(RotatingDoubleDoor), nameof(RotatingDoubleDoor.Open))]
        private static class RotatingDoubleDoorOpenPatch
        {
            private static void Postfix(RotatingDoubleDoor __instance) => NotifyDoor(__instance, 1);
        }

        [HarmonyPatch(typeof(RotatingDoubleDoor), nameof(RotatingDoubleDoor.Close))]
        private static class RotatingDoubleDoorClosePatch
        {
            private static void Postfix(RotatingDoubleDoor __instance) => NotifyDoor(__instance, 0);
        }

        [HarmonyPatch(typeof(GhostAirlock), "OnOpen")]
        private static class GhostAirlockOpenPatch
        {
            private static void Postfix(GhostAirlock __instance) => NotifyObject(__instance, WorldObjectKind.Door, 1);
        }

        [HarmonyPatch(typeof(GhostAirlock), "OnClose")]
        private static class GhostAirlockClosePatch
        {
            private static void Postfix(GhostAirlock __instance) => NotifyObject(__instance, WorldObjectKind.Door, 0);
        }

        [HarmonyPatch(typeof(GhostAirlock), "OnRotate")]
        private static class GhostAirlockRotatePatch
        {
            private static void Postfix(GhostAirlock __instance) => NotifyObject(__instance, WorldObjectKind.Door, 2);
        }

        [HarmonyPatch(typeof(PictureFrameDoorInterface), "ToggleOpenState")]
        private static class PictureFrameDoorPatch
        {
            private static void Postfix(PictureFrameDoorInterface __instance)
            {
                if (SuppressNetworkSend || __instance == null) return;
                var door = PictureFrameDoorField?.GetValue(__instance) as RotatingDoor;
                int state = (door != null && door.IsOpen()) ? 1 : 0;
                NotifyObject(__instance, WorldObjectKind.Door, state);
            }
        }

        [HarmonyPatch(typeof(GlitchedCodeDoorInterface), "ToggleOpenState")]
        private static class GlitchedCodeDoorPatch
        {
            private static void Postfix(GlitchedCodeDoorInterface __instance)
            {
                if (SuppressNetworkSend || __instance == null) return;
                var door = PictureFrameDoorField?.GetValue(__instance) as RotatingDoor;
                int state = (door != null && door.IsOpen()) ? 1 : 0;
                NotifyObject(__instance, WorldObjectKind.Door, state);
            }
        }

        [HarmonyPatch(typeof(AbstractGhostDoorInterface), "CallOpenEvent")]
        private static class GhostDoorCallOpenPatch
        {
            private static void Postfix(AbstractGhostDoorInterface __instance) => NotifyObject(__instance, WorldObjectKind.GhostDoor, 1);
        }

        [HarmonyPatch(typeof(AbstractGhostDoorInterface), "CallCloseEvent")]
        private static class GhostDoorCallClosePatch
        {
            private static void Postfix(AbstractGhostDoorInterface __instance) => NotifyObject(__instance, WorldObjectKind.GhostDoor, 0);
        }

        [HarmonyPatch(typeof(LightCodeDoor), "SetActive")]
        private static class LightCodeDoorSetActivePatch
        {
            private static void Postfix(LightCodeDoor __instance, bool toSetTo) => NotifyObject(__instance, WorldObjectKind.Door, toSetTo ? 1 : 0);
        }

        [HarmonyPatch(typeof(Campfire), nameof(Campfire.SetState))]
        private static class CampfireSetStatePatch
        {
            private static void Postfix(Campfire __instance, Campfire.State newState) =>
                NotifyObject(__instance, WorldObjectKind.Campfire, (int)newState);
        }

        [HarmonyPatch(typeof(CageElevator), "GoToFloor")]
        private static class ElevatorGoToFloorPatch
        {
            private static void Postfix(CageElevator __instance, int __0) =>
                NotifyObject(__instance, WorldObjectKind.Elevator, __0);
        }

        [HarmonyPatch(typeof(CageElevator), "GoUp")]
        private static class ElevatorGoUpPatch
        {
            private static void Postfix(CageElevator __instance)
            {
                if (__instance == null || CageElevDestIdxField == null) return;
                NotifyObject(__instance, WorldObjectKind.Elevator, (int)CageElevDestIdxField.GetValue(__instance));
            }
        }

        [HarmonyPatch(typeof(CageElevator), "GoDown")]
        private static class ElevatorGoDownPatch
        {
            private static void Postfix(CageElevator __instance)
            {
                if (__instance == null || CageElevDestIdxField == null) return;
                NotifyObject(__instance, WorldObjectKind.Elevator, (int)CageElevDestIdxField.GetValue(__instance));
            }
        }

        [HarmonyPatch(typeof(Elevator), "StartLift")]
        private static class LinearElevatorStartLiftPatch
        {
            private static void Postfix(Elevator __instance)
            {
                if (__instance == null || LinearElevGoingToEndField == null) return;
                bool goingToEnd = (bool)LinearElevGoingToEndField.GetValue(__instance);
                NotifyObject(__instance, WorldObjectKind.LinearElevator, goingToEnd ? 1 : 0);
            }
        }

        /// <summary>
        /// Translates a grounded unattached local player along with a transform-driven moving platform.
        /// </summary>
        private static void TryCarryGroundedPlayer(Transform? platformTf, Vector3 prevWorldPos, float maxRadiusSq, float minY, float maxY)
        {
            if (platformTf == null) return;
            Vector3 delta = platformTf.position - prevWorldPos;
            if (delta.sqrMagnitude < 1e-8f) return;

            if (PlayerState.IsAttached() || PlayerState.IsInsideShip()) return;
            var playerBody = Locator.GetPlayerBody();
            var playerCtrl = Locator.GetPlayerController();
            if (playerBody == null || playerCtrl == null || !playerCtrl.IsGrounded()) return;

            Vector3 localRel = platformTf.InverseTransformDirection(playerBody.GetPosition() - prevWorldPos);
            if (localRel.y >= minY && localRel.y <= maxY && (localRel.x * localRel.x + localRel.z * localRel.z) <= maxRadiusSq)
            {
                playerBody.SetPosition(playerBody.GetPosition() + delta);
                Physics.SyncTransforms();
            }
        }

        [HarmonyPatch(typeof(Elevator), "Update")]
        private static class LinearElevatorUpdatePatch
        {
            private static void Prefix(Elevator __instance, out Vector3 __state)
            {
                __state = __instance != null ? __instance.transform.position : Vector3.zero;
            }

            private static void Postfix(Elevator __instance, Vector3 __state)
            {
                if (__instance == null) return;
                TryCarryGroundedPlayer(__instance.transform, __state, 5.0f, -0.6f, 2.4f);
            }
        }

        [HarmonyPatch(typeof(NomaiElevator), "FixedUpdate")]
        private static class NomaiElevatorFixedUpdatePatch
        {
            private static void Prefix(NomaiElevator __instance, out Vector3 __state)
            {
                var root = __instance != null ? NomaiElevRootField?.GetValue(__instance) as Transform : null;
                __state = root != null ? root.position : Vector3.zero;
            }

            private static void Postfix(NomaiElevator __instance, Vector3 __state)
            {
                if (__instance == null) return;
                var root = NomaiElevRootField?.GetValue(__instance) as Transform;
                TryCarryGroundedPlayer(root, __state, 6.25f, -0.6f, 2.6f);
            }
        }

        [HarmonyPatch(typeof(NomaiElevator), "OnUpSwitchTriggered")]
        private static class NomaiElevatorUpPatch
        {
            private static void Postfix(NomaiElevator __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiElevator, 1);
        }

        [HarmonyPatch(typeof(NomaiElevator), "OnDownSwitchTriggered")]
        private static class NomaiElevatorDownPatch
        {
            private static void Postfix(NomaiElevator __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiElevator, 0);
        }

        [HarmonyPatch(typeof(DreamCandle), nameof(DreamCandle.SetLit), new Type[] { typeof(bool), typeof(bool), typeof(bool) })]
        private static class DreamCandleSetLitPatch
        {
            private static void Postfix(DreamCandle __instance, bool lit) =>
                NotifyObject(__instance, WorldObjectKind.DreamCandle, lit ? 1 : 0);
        }

        [HarmonyPatch(typeof(DreamTorch), nameof(DreamTorch.SetLit), new Type[] { typeof(bool) })]
        private static class DreamTorchSetLitPatch
        {
            private static void Postfix(DreamTorch __instance, bool lit) =>
                NotifyObject(__instance, WorldObjectKind.DreamTorch, lit ? 1 : 0);
        }

        [HarmonyPatch(typeof(OldDreamCandle), "OnPressInteract")]
        private static class OldDreamCandleInteractPatch
        {
            private static void Postfix(OldDreamCandle __instance)
            {
                if (__instance == null || OldCandleLitField == null) return;
                bool lit = (bool)OldCandleLitField.GetValue(__instance);
                NotifyObject(__instance, WorldObjectKind.OldDreamCandle, lit ? 1 : 0);
            }
        }

        [HarmonyPatch(typeof(HauntedCandle), nameof(HauntedCandle.Lit), new Type[] { typeof(bool) })]
        private static class HauntedCandleLitPatch
        {
            private static void Postfix(HauntedCandle __instance, bool lit) =>
                NotifyObject(__instance, WorldObjectKind.HauntedCandle, lit ? 1 : 0);
        }

        [HarmonyPatch(typeof(NomaiGateway), "OpenGate")]
        private static class NomaiGatewayOpenPatch
        {
            private static void Postfix(NomaiGateway __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiGateway, 1);
        }

        [HarmonyPatch(typeof(NomaiGateway), "CloseGate")]
        private static class NomaiGatewayClosePatch
        {
            private static void Postfix(NomaiGateway __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiGateway, 0);
        }

        [HarmonyPatch(typeof(SarcophagusController), "Update")]
        private static class SarcophagusUpdatePatch
        {
            private static void Prefix(SarcophagusController __instance, out int __state)
            {
                __state = GetSarcophagusState(__instance);
            }

            private static void Postfix(SarcophagusController __instance, int __state)
            {
                int now = GetSarcophagusState(__instance);
                if (now != __state && now > 0)
                    NotifyObject(__instance, WorldObjectKind.Sarcophagus, now);
            }
        }

        private static int GetSarcophagusState(SarcophagusController? sc)
        {
            if (sc == null) return 0;
            bool isOpen = SarcophagusIsOpenField != null && (bool)SarcophagusIsOpenField.GetValue(sc);
            if (isOpen) return 2;
            bool isSlightly = SarcophagusSlightlyOpenField != null && (bool)SarcophagusSlightlyOpenField.GetValue(sc);
            return isSlightly ? 1 : 0;
        }

        [HarmonyPatch(typeof(DreamObjectProjector), nameof(DreamObjectProjector.SetLit))]
        private static class DreamObjectProjectorSetLitPatch
        {
            private static void Postfix(DreamObjectProjector __instance, bool lit)
            {
                if (__instance is DreamRaftProjector) return;
                NotifyObject(__instance, WorldObjectKind.DreamObjectProjector, lit ? 1 : 0);
            }
        }

        [HarmonyPatch(typeof(DreamRaftProjector), nameof(DreamRaftProjector.SetLit))]
        private static class DreamRaftProjectorSetLitPatch
        {
            private static void Postfix(DreamRaftProjector __instance, bool lit) =>
                NotifyObject(__instance, WorldObjectKind.DreamObjectProjector, lit ? 1 : 0);
        }

        [HarmonyPatch(typeof(DreamRaftProjector), nameof(DreamRaftProjector.ExtinguishImmediately))]
        private static class DreamRaftProjectorExtinguishPatch
        {
            private static void Postfix(DreamRaftProjector __instance) =>
                NotifyObject(__instance, WorldObjectKind.DreamObjectProjector, 0);
        }

        [HarmonyPatch(typeof(DreamObjectProjection), nameof(DreamObjectProjection.SetVisible))]
        private static class DreamObjectProjectionSetVisiblePatch
        {
            private static void Postfix(DreamObjectProjection __instance, bool visible) =>
                NotifyObject(__instance, WorldObjectKind.DreamProjection, visible ? 1 : 0);
        }

        [HarmonyPatch(typeof(DreamObjectProjection), nameof(DreamObjectProjection.SetVisibleImmediate))]
        private static class DreamObjectProjectionSetVisibleImmediatePatch
        {
            private static void Postfix(DreamObjectProjection __instance, bool visible) =>
                NotifyObject(__instance, WorldObjectKind.DreamProjection, visible ? 1 : 0);
        }

        [HarmonyPatch(typeof(DreamTorchRealityProjector), "OnDetectLight")]
        private static class TorchProjectorLightPatch
        {
            private static void Postfix(DreamTorchRealityProjector __instance) =>
                NotifyObject(__instance, WorldObjectKind.TorchProjector, 1);
        }

        [HarmonyPatch(typeof(DreamTorchRealityProjector), "OnDetectDarkness")]
        private static class TorchProjectorDarknessPatch
        {
            private static void Postfix(DreamTorchRealityProjector __instance) =>
                NotifyObject(__instance, WorldObjectKind.TorchProjector, 0);
        }

        [HarmonyPatch(typeof(RaftCarrier), "OnEntry")]
        private static class RaftCarrierOnEntryPatch
        {
            private static bool Prefix(GameObject hitObj)
            {
                if (!SuppressNetworkSend && hitObj != null && hitObj.CompareTag("RaftDetector"))
                {
                    var raft = hitObj.GetComponentInParent<RaftController>();
                    var raftBody = raft != null ? raft.GetBody() : null;
                    if (raftBody != null && _remotelyDrivenRaftBodies.Contains(raftBody.GetInstanceID()))
                        return false;
                }
                return true;
            }

            private static void Postfix(RaftCarrier __instance, GameObject hitObj) => NotifyRaftCarrierEntry(__instance, hitObj);
        }

        [HarmonyPatch(typeof(RaftDock), "OnPressInteract")]
        private static class RaftDockPressInteractPatch
        {
            private static void Postfix(RaftDock __instance) =>
                NotifyObject(__instance, WorldObjectKind.RaftDock, 1);
        }

        [HarmonyPatch(typeof(RaftDock), "UndockRaftAfterDelay")]
        private static class RaftDockUndockAfterDelayPatch
        {
            private static void Prefix(RaftDock __instance, ref RaftController? __state)
            {
                __state = RaftCarrierRaftField?.GetValue(__instance) as RaftController;
            }

            private static void Postfix(RaftDock __instance, RaftController? __state)
            {
                if (__state != null)
                    EnsureRaftUnsuspendedAndActive(__state);
            }
        }

        [HarmonyPatch(typeof(RaftController), "OnOccupantExitSector")]
        private static class RaftControllerExitSectorPatch
        {
            private static bool Prefix(RaftController __instance)
            {
                if (__instance == null)
                    return true;
                var dock = RaftControllerDockField?.GetValue(__instance);
                if (dock == null)
                    return false;
                return true;
            }
        }

        private static bool IsHatchOpenOrOpening(HatchController hatch)
        {
            bool opening = HatchOpeningField != null && (bool)HatchOpeningField.GetValue(hatch);
            if (opening)
                return true;
            bool closing = HatchClosingField != null && (bool)HatchClosingField.GetValue(hatch);
            if (closing)
                return false;
            var hatchObj = HatchObjectField?.GetValue(hatch) as GameObject;
            return hatchObj != null && !hatchObj.activeSelf;
        }

        private static void EnsureHatchInteractReady(HatchController hatch, bool closed)
        {
            try
            {
                if (closed && HatchObjectField?.GetValue(hatch) is GameObject hatchObj && !hatchObj.activeSelf)
                    hatchObj.SetActive(true);

                if (HatchInteractVolField?.GetValue(hatch) is SingleInteractionVolume vol)
                {
                    if (!vol.gameObject.activeSelf)
                        vol.gameObject.SetActive(true);
                    if (!vol.enabled)
                        vol.enabled = true;
                    vol.ResetInteraction();
                    vol.EnableInteraction();

                    var col = vol.GetComponent<Collider>();
                    if (col != null && !col.enabled)
                        col.enabled = true;
                    if (vol is InteractReceiver ir && InteractReceiverOwColliderField?.GetValue(ir) is OWCollider owc)
                        owc.SetActivation(true);
                }
            }
            catch { }
        }

        private static void NormalizeHatchTransitionTimer(HatchController hatch, bool targetOpening)
        {
            try
            {
                if (HatchTimeSinceRotField == null || HatchOpenTimeField == null)
                    return;

                bool wasOpening = HatchOpeningField != null && (bool)HatchOpeningField.GetValue(hatch);
                bool wasClosing = HatchClosingField != null && (bool)HatchClosingField.GetValue(hatch);
                float openTime = Mathf.Max(0.05f, (float)HatchOpenTimeField.GetValue(hatch));
                float t = (float)HatchTimeSinceRotField.GetValue(hatch);

                if ((targetOpening && wasClosing) || (!targetOpening && wasOpening))
                {
                    HatchTimeSinceRotField.SetValue(hatch, Mathf.Clamp(openTime - t, 0f, openTime));
                }
                else if (t >= openTime || t < 0f)
                {
                    HatchTimeSinceRotField.SetValue(hatch, 0f);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(HatchController), "OpenHatch")]
        private static class HatchOpenPatch
        {
            private static bool Prefix(HatchController __instance)
            {
                if (__instance == null)
                    return true;

                bool opening = HatchOpeningField != null && (bool)HatchOpeningField.GetValue(__instance);
                var hatchObj = HatchObjectField?.GetValue(__instance) as GameObject;
                var hatchTf = HatchTransformField?.GetValue(__instance) as Transform;
                Quaternion openedQ = HatchOpenedQuatField != null ? (Quaternion)HatchOpenedQuatField.GetValue(__instance) : Quaternion.identity;
                if (opening || (hatchObj != null && !hatchObj.activeSelf && hatchTf != null && Quaternion.Angle(hatchTf.localRotation, openedQ) < 0.5f))
                {
                    return false;
                }

                NormalizeHatchTransitionTimer(__instance, targetOpening: true);
                return true;
            }

            private static void Postfix(HatchController __instance) =>
                NotifyObject(__instance, WorldObjectKind.ShipHatch, 1);
        }

        [HarmonyPatch(typeof(HatchController), "CloseHatch")]
        private static class HatchClosePatch
        {
            private static bool Prefix(HatchController __instance)
            {
                if (__instance == null)
                    return true;

                bool opening = HatchOpeningField != null && (bool)HatchOpeningField.GetValue(__instance);
                bool closing = HatchClosingField != null && (bool)HatchClosingField.GetValue(__instance);
                var hatchObj = HatchObjectField?.GetValue(__instance) as GameObject;
                var hatchTf = HatchTransformField?.GetValue(__instance) as Transform;
                Quaternion closedQ = HatchClosedQuatField != null ? (Quaternion)HatchClosedQuatField.GetValue(__instance) : Quaternion.identity;
                if (!opening && (closing || (hatchObj != null && hatchObj.activeSelf && hatchTf != null && Quaternion.Angle(hatchTf.localRotation, closedQ) < 0.5f)))
                {
                    EnsureHatchInteractReady(__instance, closed: true);
                    return false;
                }

                NormalizeHatchTransitionTimer(__instance, targetOpening: false);
                return true;
            }

            private static void Postfix(HatchController __instance)
            {
                EnsureHatchInteractReady(__instance, closed: true);
                NotifyObject(__instance, WorldObjectKind.ShipHatch, 0);
            }
        }

        [HarmonyPatch(typeof(HatchController), "FixedUpdate")]
        private static class HatchFixedUpdatePatch
        {
            private static void Postfix(HatchController __instance)
            {
                if (__instance == null)
                    return;

                bool opening = HatchOpeningField != null && (bool)HatchOpeningField.GetValue(__instance);
                bool closing = HatchClosingField != null && (bool)HatchClosingField.GetValue(__instance);
                var hatchTf = HatchTransformField?.GetValue(__instance) as Transform;
                if (hatchTf == null)
                    return;

                if (opening)
                {
                    Quaternion openedQ = HatchOpenedQuatField != null ? (Quaternion)HatchOpenedQuatField.GetValue(__instance) : Quaternion.identity;
                    if (Quaternion.Angle(hatchTf.localRotation, openedQ) < 0.1f)
                    {
                        hatchTf.localRotation = openedQ;
                        HatchOpeningField?.SetValue(__instance, false);
                        if (HatchOpenTimeField != null && HatchTimeSinceRotField != null)
                            HatchTimeSinceRotField.SetValue(__instance, (float)HatchOpenTimeField.GetValue(__instance));
                        __instance.enabled = false;
                    }
                }
                else if (closing)
                {
                    Quaternion closedQ = HatchClosedQuatField != null ? (Quaternion)HatchClosedQuatField.GetValue(__instance) : Quaternion.identity;
                    if (Quaternion.Angle(hatchTf.localRotation, closedQ) < 0.1f)
                    {
                        hatchTf.localRotation = closedQ;
                        HatchClosingField?.SetValue(__instance, false);
                        if (HatchOpenTimeField != null && HatchTimeSinceRotField != null)
                            HatchTimeSinceRotField.SetValue(__instance, (float)HatchOpenTimeField.GetValue(__instance));
                        __instance.enabled = false;
                        EnsureHatchInteractReady(__instance, closed: true);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(HatchController), "OnPressInteract")]
        private static class HatchPressInteractPatch
        {
            private static void Prefix(HatchController __instance)
            {
                if (__instance == null)
                    return;

                if (!PlayerState.IsInsideShip() && _shipTractorBeamSwitch != null)
                {
                    // Activate upward tractor beam LOCALLY ONLY for the exterior player climbing in;
                    // do not broadcast ActivateTractorBeam globally so passengers inside aren't trapped.
                    RunSuppressed(() => _shipTractorBeamSwitch.ActivateTractorBeam());
                }
            }
        }

        [HarmonyPatch]
        private static class InteractZoneUpdatePatch
        {
            [HarmonyReversePatch]
            [HarmonyPatch(typeof(SingleInteractionVolume), "UpdateInteractVolume")]
            private static void SingleInteractionVolumeUpdateStub(SingleInteractionVolume instance)
            {
                // Stub replaced by Harmony reverse patch
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(InteractZone), "UpdateInteractVolume")]
            private static bool Prefix(InteractZone __instance)
            {
                if (__instance == null || _shipHatchInteractZone == null || __instance != _shipHatchInteractZone)
                    return true;

                var cam = InteractZonePlayerCamField?.GetValue(__instance) as OWCamera ?? Locator.GetPlayerCamera();
                if (cam == null)
                    return true;

                float angle = 2f * Vector3.Angle(cam.transform.forward, __instance.transform.forward);
                bool focused = PlayerState.IsInsideShip() ? angle <= 80f : angle >= 280f;
                InteractZoneFocusedField?.SetValue(__instance, focused);
                SingleInteractionVolumeUpdateStub(__instance);
                return false;
            }
        }

        [HarmonyPatch(typeof(ShipTractorBeamSwitch), nameof(ShipTractorBeamSwitch.ActivateTractorBeam))]
        private static class TractorBeamActivatePatch
        {
            private static bool Prefix(ShipTractorBeamSwitch __instance)
            {
                // If local player is currently inside/buckled in ship and NOT explicitly opening hatch from outside,
                // prevent remote exit triggers from activating upward tractor beam and trapping local player inside.
                if (SuppressNetworkSend && (PlayerState.IsInsideShip() || IsBuckledToSharedShip || PlayerState.AtFlightConsole()))
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(ShipTractorBeamSwitch), nameof(ShipTractorBeamSwitch.DeactivateTractorBeam))]
        private static class TractorBeamDeactivatePatch
        {
            private static void Postfix(ShipTractorBeamSwitch __instance) =>
                NotifyObject(__instance, WorldObjectKind.ShipTractorBeam, 0);
        }

        [HarmonyPatch(typeof(EclipseCodeController3), "GoUp")]
        private static class EclipseCodeGoUpPatch
        {
            private static void Postfix(EclipseCodeController3 __instance)
            {
                if (__instance == null || EclipseCodeCurrentIdxField == null) return;
                NotifyObject(__instance, WorldObjectKind.EclipseCode, (int)EclipseCodeCurrentIdxField.GetValue(__instance));
            }
        }

        [HarmonyPatch(typeof(EclipseCodeController3), "GoDown")]
        private static class EclipseCodeGoDownPatch
        {
            private static void Postfix(EclipseCodeController3 __instance)
            {
                if (__instance == null || EclipseCodeCurrentIdxField == null) return;
                NotifyObject(__instance, WorldObjectKind.EclipseCode, (int)EclipseCodeCurrentIdxField.GetValue(__instance));
            }
        }

        [HarmonyPatch(typeof(RotaryDial), nameof(RotaryDial.StopRotation))]
        private static class RotaryDialStopPatch
        {
            private static void Postfix(RotaryDial __instance)
            {
                if (__instance == null) return;
                NotifyObject(__instance, WorldObjectKind.RotaryDial, __instance.GetSymbolSelected());
            }
        }

        [HarmonyPatch(typeof(PlayerAudioController), nameof(PlayerAudioController.PlayMarshmallowBlowOut))]
        private static class BlowOutAudioSuppressPatch
        {
            private static bool Prefix() => !_suppressBlowOutAudio;
        }

        [HarmonyPatch(typeof(PrisonCellElevator), "CallElevatorToFloor")]
        private static class PrisonCellElevPatch
        {
            private static void Postfix(PrisonCellElevator __instance, int floorIndex) =>
                NotifyObject(__instance, WorldObjectKind.PrisonCellElevator, floorIndex);
        }

        [HarmonyPatch(typeof(WineCellarSwitch), "OnPressInteract")]
        private static class WineCellarSwitchPatch
        {
            private static void Postfix(WineCellarSwitch __instance) =>
                NotifyObject(__instance, WorldObjectKind.WineCellarSwitch, 1);
        }

        [HarmonyPatch(typeof(OWItemSocket), nameof(OWItemSocket.PlaceIntoSocket))]
        private static class ItemSocketPlacePatch
        {
            private static void Postfix(OWItemSocket __instance, OWItem item, bool __result)
            {
                if (!SuppressNetworkSend && __result && __instance != null && item != null && __instance.gameObject.scene.IsValid())
                {
                    var pkt = new ItemSocketSyncPacket
                    {
                        SocketPath = GetTransformPath(__instance.transform),
                        ItemPath = GetTransformPath(item.transform),
                        IsSocketed = true
                    };
                    _knownSocketStates[pkt.SocketPath] = pkt;
                    OnLocalItemSocketChanged?.Invoke(pkt);
                }
            }
        }

        [HarmonyPatch(typeof(OWItemSocket), nameof(OWItemSocket.RemoveFromSocket))]
        private static class ItemSocketRemovePatch
        {
            private static void Postfix(OWItemSocket __instance, OWItem __result)
            {
                if (!SuppressNetworkSend && __result != null && __instance != null && __instance.gameObject.scene.IsValid())
                {
                    var pkt = new ItemSocketSyncPacket
                    {
                        SocketPath = GetTransformPath(__instance.transform),
                        ItemPath = GetTransformPath(__result.transform),
                        IsSocketed = false
                    };
                    _knownSocketStates[pkt.SocketPath] = pkt;
                    OnLocalItemSocketChanged?.Invoke(pkt);
                }
            }
        }

        [HarmonyPatch(typeof(TimeLoop), nameof(TimeLoop.RestartTimeLoop))]
        private static class RestartTimeLoopPatch
        {
            private static void Postfix()
            {
                ClearLoopState();
                if (!SuppressNetworkSend)
                    OnLocalLoopRestarted?.Invoke();
            }
        }

        [HarmonyPatch(typeof(NomaiMultiPartDoor), nameof(NomaiMultiPartDoor.Open))]
        private static class NomaiMultiPartDoorOpenPatch
        {
            private static void Postfix(NomaiMultiPartDoor __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiMultiPartDoor, 1);
        }

        [HarmonyPatch(typeof(NomaiMultiPartDoor), nameof(NomaiMultiPartDoor.Close))]
        private static class NomaiMultiPartDoorClosePatch
        {
            private static void Postfix(NomaiMultiPartDoor __instance) =>
                NotifyObject(__instance, WorldObjectKind.NomaiMultiPartDoor, 0);
        }

        [HarmonyPatch(typeof(NomaiMultiPartDoor), nameof(NomaiMultiPartDoor.Cycle))]
        private static class NomaiMultiPartDoorCyclePatch
        {
            private static void Postfix(NomaiMultiPartDoor __instance)
            {
                if (__instance == null) return;
                bool targetOpen = __instance.IsOpening() || __instance.IsOpen();
                NotifyObject(__instance, WorldObjectKind.NomaiMultiPartDoor, targetOpen ? 1 : 0);
            }
        }

        [HarmonyPatch(typeof(SlideProjector), "NextSlide")]
        private static class SlideProjectorNextSlidePatch
        {
            private static void Postfix(SlideProjector __instance) =>
                NotifyObject(__instance, WorldObjectKind.SlideProjector, 1);
        }

        [HarmonyPatch(typeof(SlideProjector), "PreviousSlide")]
        private static class SlideProjectorPrevSlidePatch
        {
            private static void Postfix(SlideProjector __instance) =>
                NotifyObject(__instance, WorldObjectKind.SlideProjector, 2);
        }

        [HarmonyPatch(typeof(SingleLightSensor), "UpdateIllumination")]
        private static class SingleLightSensorUpdateIlluminationPatch
        {
            private static void Postfix(SingleLightSensor __instance)
            {
                if (__instance == null || !__instance.gameObject.scene.IsValid())
                    return;

                if (SingleLightSensorIlluminatedField == null)
                    return;

                // Record whether native local light sources already lit this sensor before any remote proxy check.
                int sensorId = __instance.GetInstanceID();
                if ((bool)SingleLightSensorIlluminatedField.GetValue(__instance))
                {
                    _nativeSensorIlluminatedTime[sensorId] = Time.unscaledTime;
                    return;
                }
                _nativeSensorIlluminatedTime.Remove(sensorId);

                bool detectFlash = SingleLightSensorDetectFlashlightField != null && (bool)SingleLightSensorDetectFlashlightField.GetValue(__instance);
                bool detectLantern = SingleLightSensorDetectDreamLanternsField != null && (bool)SingleLightSensorDetectDreamLanternsField.GetValue(__instance);
                if (!detectFlash && !detectLantern)
                    return;

                var proxies = RemotePlayerProxy.ActiveProxies;
                if (proxies == null || proxies.Count == 0)
                    return;

                Vector3 sensorOffset = SingleLightSensorLocalOffsetField != null ? (Vector3)SingleLightSensorLocalOffsetField.GetValue(__instance) : Vector3.zero;
                Vector3 sensorPos = __instance.transform.TransformPoint(sensorOffset);

                float maxDist = SingleLightSensorMaxDistanceField != null ? (float)SingleLightSensorMaxDistanceField.GetValue(__instance) : 35f;
                if (float.IsNaN(maxDist) || float.IsInfinity(maxDist) || maxDist > 80f) maxDist = 75f;
                else if (maxDist <= 0.01f) maxDist = 35f;
                float maxDistSqr = maxDist * maxDist;

                bool directional = SingleLightSensorDirectionalField != null && (bool)SingleLightSensorDirectionalField.GetValue(__instance);
                Vector3 localDir = SingleLightSensorLocalDirField != null ? (Vector3)SingleLightSensorLocalDirField.GetValue(__instance) : Vector3.forward;
                float detectAngle = SingleLightSensorDetectionAngleField != null ? (float)SingleLightSensorDetectionAngleField.GetValue(__instance) : 60f;
                bool checkOcclusion = SingleLightSensorCheckOcclusionField == null || (bool)SingleLightSensorCheckOcclusionField.GetValue(__instance);

                for (int i = 0; i < proxies.Count; i++)
                {
                    var proxy = proxies[i];
                    if (proxy == null)
                        continue;

                    bool hasBeam = (detectFlash && proxy.FlashlightOn) || (detectLantern && proxy.LanternFocused);
                    if (!hasBeam)
                        continue;

                    Vector3 toSensor = sensorPos - proxy.FlashlightPosition;
                    float sqrDist = toSensor.sqrMagnitude;
                    if (sqrDist > maxDistSqr || sqrDist < 0.001f)
                        continue;

                    float dist = Mathf.Sqrt(sqrDist);
                    Vector3 dirToSensor = toSensor / dist;

                    // Remote player packet carries body yaw without camera pitch: check horizontal cone + generous 3D pitch window
                    Vector3 up = proxy.PlayerTransform != null ? proxy.PlayerTransform.up : Vector3.up;
                    Vector3 flatFwd = Vector3.ProjectOnPlane(proxy.FlashlightForward, up);
                    Vector3 flatDir = Vector3.ProjectOnPlane(dirToSensor, up);
                    if (flatFwd.sqrMagnitude > 0.001f && flatDir.sqrMagnitude > 0.001f)
                    {
                        if (Vector3.Angle(flatFwd, flatDir) > 32f)
                            continue;
                    }
                    if (Vector3.Angle(proxy.FlashlightForward, dirToSensor) > 65f)
                        continue;

                    Vector3 sensorWorldDir = directional ? __instance.transform.TransformDirection(localDir).normalized : Vector3.zero;

                    // Directional sensor acceptance angle check
                    if (directional)
                    {
                        if (Vector3.Angle(sensorWorldDir, -dirToSensor) > detectAngle)
                            continue;
                    }

                    // Occlusion check
                    if (checkOcclusion)
                    {
                        if (SingleLightSensorCheckOcclusionMethod != null)
                        {
                            try
                            {
                                bool isOccluded = (bool)SingleLightSensorCheckOcclusionMethod.Invoke(__instance, new object[] { proxy.FlashlightPosition, sensorPos, sensorWorldDir, true });
                                if (isOccluded)
                                    continue;
                            }
                            catch
                            {
                                if (Physics.Raycast(proxy.FlashlightPosition, dirToSensor, dist - 0.1f, OWLayerMask.physicalMask))
                                    continue;
                            }
                        }
                        else if (Physics.Raycast(proxy.FlashlightPosition, dirToSensor, dist - 0.1f, OWLayerMask.physicalMask))
                        {
                            continue;
                        }
                    }

                    // Successfully illuminated by remote player!
                    SingleLightSensorIlluminatedField.SetValue(__instance, true);
                    break;
                }
            }
        }

        [HarmonyPatch(typeof(DreamWorldController), nameof(DreamWorldController.SpawnInDreamWorld))]
        private static class DreamWorldSpawnPatch
        {
            private static void Postfix() => EnsureBuiltAndReapply();
        }

        [HarmonyPatch(typeof(DreamWorldController), nameof(DreamWorldController.EnterDreamWorld))]
        private static class DreamWorldEnterPatch
        {
            private static void Postfix() => EnsureBuiltAndReapply();
        }

        // ── Dream World GhostBrain Synchronization ─────────────────────────────

        public static void ApplyGhostSync(GhostSyncPacket pkt)
        {
            if (pkt == null || string.IsNullOrEmpty(pkt.GhostPath) || pkt.OwnerPlayerId == LocalPlayerId)
                return;

            if (!_remoteGhostStates.TryGetValue(pkt.GhostPath, out RemoteGhostState? state))
            {
                state = new RemoteGhostState();
                _remoteGhostStates[pkt.GhostPath] = state;
            }

            state.Packet = pkt;
            state.LastReceiveTime = Time.unscaledTime;
        }

        public static void CollectLocalGhostSyncs(List<GhostSyncPacket> outPackets)
        {
            outPackets.Clear();
            if (_ghostBrains.Count == 0 || LocalPlayerId == 0)
                return;

            bool localInDream = PlayerState.InDreamWorld() && !PlayerState.IsDead();
            bool lowestDreamPlayer = IsLowestLivingDreamWorldPlayer();

            foreach (var kvp in _ghostBrains)
            {
                string path = kvp.Key;
                GhostBrain? brain = kvp.Value;
                if (brain == null || !brain.gameObject.activeInHierarchy)
                    continue;

                if (IsGhostRemotelyOwned(path, brain, out RemoteGhostState? remote) && remote != null)
                    continue;

                GhostData? data = GhostBrainDataField?.GetValue(brain) as GhostData;
                GhostController? ctrl = GhostBrainControllerField?.GetValue(brain) as GhostController;
                bool localAlert = IsGhostAlertedToLocal(brain, data, ctrl);

                if (!localAlert)
                {
                    if (!localInDream || !lowestDreamPlayer)
                        continue;
                }

                AstroObject? refAstro = AstroSyncHelper.ResolveReference((int)AstroObject.Name.DreamWorld);
                if (refAstro == null)
                    refAstro = AstroSyncHelper.GetBestReference(brain.transform.position);
                if (refAstro == null)
                    continue;

                int refId = (int)refAstro.GetAstroObjectName();
                Vector3 lp = refAstro.transform.InverseTransformPoint(brain.transform.position);
                Quaternion lr = Quaternion.Inverse(refAstro.transform.rotation) * brain.transform.rotation;

                int rawAction = data != null ? (int)data.currentAction : -1;
                byte actionByte = (byte)(rawAction < 0 ? 255 : Mathf.Clamp(rawAction, 0, 254));

                DreamLanternController? lantern = ctrl != null ? (GhostControllerLanternField?.GetValue(ctrl) as DreamLanternController) : null;
                float focus = lantern != null ? lantern.GetFocus() : 0f;
                bool concealed = lantern != null && lantern.IsConcealed();

                GhostGrabController? grabCtrl = ctrl != null ? (GhostControllerGrabField?.GetValue(ctrl) as GhostGrabController) : null;
                bool grabbing = grabCtrl != null && GhostGrabPlayerAttachedField != null && (bool)GhostGrabPlayerAttachedField.GetValue(grabCtrl);

                outPackets.Add(new GhostSyncPacket
                {
                    OwnerPlayerId = LocalPlayerId,
                    TargetPlayerId = localAlert ? LocalPlayerId : 0u,
                    GhostPath = path,
                    RefBodyId = refId,
                    Position = new NetVec3(lp.x, lp.y, lp.z),
                    Rotation = new NetQuat(lr.x, lr.y, lr.z, lr.w),
                    ActionState = actionByte,
                    LanternFocus = focus,
                    LanternConcealed = concealed,
                    GrabbingTarget = grabbing
                });
            }
        }

        private static bool IsLowestLivingDreamWorldPlayer()
        {
            if (!PlayerState.InDreamWorld() || PlayerState.IsDead() || LocalPlayerId == 0)
                return false;

            var proxies = RemotePlayerProxy.ActiveProxies;
            for (int i = 0; i < proxies.Count; i++)
            {
                var p = proxies[i];
                if (p == null || p.IsDead || !p.HasPlayerState)
                    continue;
                if (p.PlayerRefBodyId == (int)AstroObject.Name.DreamWorld && p.PlayerId < LocalPlayerId)
                    return false;
            }
            return true;
        }

        private static bool IsGhostAlertedToLocal(GhostBrain brain, GhostData? data, GhostController? ctrl)
        {
            if (!PlayerState.InDreamWorld() || PlayerState.IsDead())
                return false;

            GhostGrabController? grabCtrl = ctrl != null ? (GhostControllerGrabField?.GetValue(ctrl) as GhostGrabController) : null;
            if (grabCtrl != null && GhostGrabPlayerAttachedField != null && (bool)GhostGrabPlayerAttachedField.GetValue(grabCtrl))
                return true;

            if (data == null)
                return false;

            if (data.threatAwareness >= GhostData.ThreatAwareness.SomethingIsAmiss || data.isPlayerLocationKnown)
                return true;

            int act = (int)data.currentAction;
            return act == 40 || act == 45 || act == 46 || act == 50 || act == 51 || act == 52 || act == 60;
        }

        private static bool IsGhostRemotelyOwned(string path, GhostBrain brain, out RemoteGhostState? remote)
        {
            if (!_remoteGhostStates.TryGetValue(path, out remote) || remote == null || remote.Packet == null)
                return false;

            if (remote.Packet.OwnerPlayerId == 0 || remote.Packet.OwnerPlayerId == LocalPlayerId)
                return false;

            if ((Time.unscaledTime - remote.LastReceiveTime) > 1.5f)
                return false;

            GhostData? data = GhostBrainDataField?.GetValue(brain) as GhostData;
            GhostController? ctrl = GhostBrainControllerField?.GetValue(brain) as GhostController;
            bool localAlert = IsGhostAlertedToLocal(brain, data, ctrl);

            // Remote player actively targeting/chasing/grabbing -> remote wins unless local is grabbing or wins deterministic tie-break
            if (remote.Packet.TargetPlayerId != 0 && remote.Packet.TargetPlayerId != LocalPlayerId)
            {
                if (!localAlert)
                    return true;

                GhostGrabController? grabCtrl = ctrl != null ? (GhostControllerGrabField?.GetValue(ctrl) as GhostGrabController) : null;
                bool localGrabbing = grabCtrl != null && GhostGrabPlayerAttachedField != null && (bool)GhostGrabPlayerAttachedField.GetValue(grabCtrl);
                if (remote.Packet.GrabbingTarget && !localGrabbing)
                    return true;
                if (localGrabbing && !remote.Packet.GrabbingTarget)
                    return false;

                return remote.Packet.OwnerPlayerId < LocalPlayerId;
            }

            // Idle patrol ownership: if local player just got alerted, local takes over; otherwise defer to lowest DreamWorld player
            if (localAlert)
                return false;

            return !IsLowestLivingDreamWorldPlayer();
        }

        private static void DriveRemoteGhost(GhostBrain brain, RemoteGhostState state, float dt)
        {
            GhostSyncPacket pkt = state.Packet;
            Vector3 lp = new Vector3(pkt.Position.X, pkt.Position.Y, pkt.Position.Z);
            Quaternion lr = new Quaternion(pkt.Rotation.X, pkt.Rotation.Y, pkt.Rotation.Z, pkt.Rotation.W);
            if (lr.x == 0f && lr.y == 0f && lr.z == 0f && lr.w == 0f)
                lr = Quaternion.identity;

            if (!AstroSyncHelper.TryToWorld(pkt.RefBodyId, lp, lr, out Vector3 targetWorldPos, out Quaternion targetWorldRot))
                return;

            Vector3 prevWorldPos = brain.transform.position;
            Quaternion prevWorldRot = brain.transform.rotation;
            if (!state.HasSmoothed || (prevWorldPos - targetWorldPos).sqrMagnitude > 400f)
            {
                state.SmoothedPos = targetWorldPos;
                state.SmoothedRot = targetWorldRot;
                state.HasSmoothed = true;
            }
            else if (dt > 0f)
            {
                float t = 1f - Mathf.Exp(-16f * dt);
                state.SmoothedPos = Vector3.Lerp(brain.transform.position, targetWorldPos, t);
                state.SmoothedRot = Quaternion.Slerp(brain.transform.rotation, targetWorldRot, t);
            }
            else
            {
                state.SmoothedPos = brain.transform.position;
                state.SmoothedRot = brain.transform.rotation;
            }

            brain.transform.SetPositionAndRotation(state.SmoothedPos, state.SmoothedRot);

            GhostController? ctrl = GhostBrainControllerField?.GetValue(brain) as GhostController;
            GhostEffects? effects = GhostBrainEffectsField?.GetValue(brain) as GhostEffects;
            GhostSensors? sensors = GhostBrainSensorsField?.GetValue(brain) as GhostSensors;
            if (ctrl != null && dt > 0.0001f)
            {
                Vector3 worldVel = (state.SmoothedPos - prevWorldPos) / dt;
                Transform? nodeRoot = GhostControllerNodeRootField?.GetValue(ctrl) as Transform ?? brain.transform.parent;
                Vector3 nodeVel = nodeRoot != null
                    ? nodeRoot.InverseTransformDirection(worldVel)
                    : brain.transform.InverseTransformDirection(worldVel);
                GhostControllerVelField?.SetValue(ctrl, nodeVel);

                Vector3 up = state.SmoothedRot * Vector3.up;
                Vector3 prevFwd = Vector3.ProjectOnPlane(prevWorldRot * Vector3.forward, up);
                Vector3 currFwd = Vector3.ProjectOnPlane(state.SmoothedRot * Vector3.forward, up);
                float yawDeltaDeg = (prevFwd.sqrMagnitude > 0.001f && currFwd.sqrMagnitude > 0.001f)
                    ? Vector3.SignedAngle(prevFwd, currFwd, up)
                    : 0f;
                GhostControllerAngVelField?.SetValue(ctrl, yawDeltaDeg / dt);
            }

            if (pkt.TargetPlayerId == 0 && sensors != null && PlayerState.InDreamWorld() && !PlayerState.IsDead())
            {
                try { sensors.Update_Sensors(); } catch { }
            }

            if (ctrl != null && GhostControllerLanternField?.GetValue(ctrl) is DreamLanternController lantern)
            {
                if (!lantern.IsLit())
                    lantern.SetLit(true);
                if (lantern.IsConcealed() != pkt.LanternConcealed)
                    lantern.SetConcealed(pkt.LanternConcealed);
                lantern.SetFocus(pkt.LanternFocus);
            }

            if (effects != null)
            {
                int act = pkt.ActionState == 255 ? -1 : pkt.ActionState;
                if (act == 50 || act == 51)
                    effects.SetMovementStyle(GhostEffects.MovementStyle.Chase);
                else if (act == 52 || act == 40 || act == 45)
                    effects.SetMovementStyle(GhostEffects.MovementStyle.Stalk);
                else
                    effects.SetMovementStyle(GhostEffects.MovementStyle.Normal);

                if (state.LastAnimActionState != act || state.LastGrabbing != pkt.GrabbingTarget)
                {
                    if (pkt.GrabbingTarget || act == 60)
                        effects.PlayGrabAnimation();
                    else if (act == 46)
                        effects.PlayCallForHelpAnimation();
                    else if (state.LastAnimActionState == 10 && act != 10)
                        effects.PlayWakeUpAnimation();
                    else if (act == 10)
                        effects.PlaySleepAnimation();
                    else if (state.LastGrabbing || state.LastAnimActionState == 10 || state.LastAnimActionState == 46 || state.LastAnimActionState == 60)
                        effects.PlayDefaultAnimation();

                    state.LastAnimActionState = act;
                    state.LastGrabbing = pkt.GrabbingTarget;
                }

                effects.Update_Effects();
            }
        }

        [HarmonyPatch(typeof(GhostBrain), "FixedUpdate")]
        private static class GhostBrainFixedUpdatePatch
        {
            private static bool Prefix(GhostBrain __instance)
            {
                if (__instance == null)
                    return true;
                string path = GetTransformPath(__instance.transform);
                if (IsGhostRemotelyOwned(path, __instance, out RemoteGhostState? remote))
                {
                    // While remote owner only patrols idly (TargetPlayerId == 0), keep local sensors/threat active
                    // so non-owner players can still be detected and claim local chase/grab ownership cleanly.
                    if (remote != null && remote.Packet.TargetPlayerId == 0 && PlayerState.InDreamWorld() && !PlayerState.IsDead())
                    {
                        GhostController? ctrl = GhostBrainControllerField?.GetValue(__instance) as GhostController;
                        GhostSensors? sensors = GhostBrainSensorsField?.GetValue(__instance) as GhostSensors;
                        GhostData? data = GhostBrainDataField?.GetValue(__instance) as GhostData;
                        if (ctrl != null && sensors != null && data != null)
                        {
                            try
                            {
                                sensors.FixedUpdate_Sensors();
                                data.FixedUpdate_Data(ctrl, sensors);
                                GhostBrainFixedUpdateThreatMethod?.Invoke(__instance, null);
                            }
                            catch { }
                        }
                    }
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(GhostBrain), "Update")]
        private static class GhostBrainUpdatePatch
        {
            private static bool Prefix(GhostBrain __instance)
            {
                if (__instance == null)
                    return true;
                string path = GetTransformPath(__instance.transform);
                if (IsGhostRemotelyOwned(path, __instance, out RemoteGhostState? remote) && remote != null)
                {
                    DriveRemoteGhost(__instance, remote, Time.deltaTime);
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(GhostSensors), "OnEnterContactTrigger")]
        private static class GhostSensorsContactPatch
        {
            private static bool Prefix(GhostSensors __instance)
            {
                if (__instance == null)
                    return true;
                GhostBrain? brain = __instance.GetComponentInParent<GhostBrain>();
                if (brain == null)
                    return true;
                string path = GetTransformPath(brain.transform);
                if (IsGhostRemotelyOwned(path, brain, out RemoteGhostState? remote) && remote != null &&
                    remote.Packet.TargetPlayerId != 0 && remote.Packet.TargetPlayerId != LocalPlayerId)
                {
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(GhostSensors), "OnEnterGuardVolume")]
        private static class GhostSensorsGuardPatch
        {
            private static bool Prefix(GhostSensors __instance)
            {
                if (__instance == null)
                    return true;
                GhostBrain? brain = __instance.GetComponentInParent<GhostBrain>();
                if (brain == null)
                    return true;
                string path = GetTransformPath(brain.transform);
                if (IsGhostRemotelyOwned(path, brain, out RemoteGhostState? remote) && remote != null &&
                    remote.Packet.TargetPlayerId != 0 && remote.Packet.TargetPlayerId != LocalPlayerId)
                {
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(GhostGrabController), "GrabPlayer")]
        private static class GhostGrabControllerGrabPatch
        {
            private static bool Prefix(GhostGrabController __instance)
            {
                if (__instance == null)
                    return true;
                GhostBrain? brain = __instance.GetComponentInParent<GhostBrain>();
                if (brain == null)
                    return true;
                string path = GetTransformPath(brain.transform);
                if (IsGhostRemotelyOwned(path, brain, out RemoteGhostState? remote) && remote != null &&
                    remote.Packet.TargetPlayerId != 0 && remote.Packet.TargetPlayerId != LocalPlayerId)
                {
                    return false;
                }
                return true;
            }
        }
    }
}
