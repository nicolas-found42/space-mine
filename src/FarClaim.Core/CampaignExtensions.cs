namespace FarClaim.Core;

public sealed partial class Campaign
{
    private void StepExtensions()
    {
        foreach (var ship in State.Ships)
            if (ship.Id != State.Flagship && ship.OverheatMask != 0)
                StepShipOverheat(ship, 1f);
        StepCombinedArms();
        StepHubsAndFeeders();
        StepGovernance();
        StepDepotTenders();
        MaintainRelics();
        StepStrategicDiplomacyAndMarkets();
        StepLifts();
        StepEndgameCrisisAndMegastructures();
        StepCorridorCrises();
        StepCharterSolvency();
        StepReliefHaul();
        StepTollRefining();
        StepRenewingDeposits();
        StepFleetOrders();
        StepShipSystems();
    }

    private ActionResult ExecuteExtension(Command command) => command switch
    {
        CreateSquadron squad => CreateSquadronTemplate(squad),
        AssignToSquadron assignSquad => AssignShipToSquadron(assignSquad),
        ReinforceSquadron reinforce => ReinforceSquadronTemplate(reinforce),
        SetAutoResumeWithdrawals autoResume => ToggleAutoResumeWithdrawals(autoResume.Enabled),
        CatalogDesign cmd => UpdateCatalog(cmd),
        SaveFitDoctrine saveDoc => SaveDoctrineTemplate(saveDoc),
        ApplyFitDoctrine applyDoc => ApplyDoctrineTemplate(applyDoc),
        DeleteDesign cmd => RemoveDesign(cmd.Id),
        RenameShip cmd => RegisterName(cmd),
        InstallDesign cmd => Install(cmd),
        BuildDesign cmd => OrderDesign(cmd),
        RoutePower cmd => SwitchBus(cmd),
        SupplyYard cmd => PurchaseSupply(cmd),
        LaunchCutter => DispatchTender(cut: true),
        LaunchTender => DispatchTender(),
        EstablishTenderGroup tenders => CreateDepotTender(tenders),
        OrderTenderDelivery delivery => DispatchDepotTender(delivery),
        RecallTenderGroup recall => RecallDepotTender(recall),
        SetCrest cmd => ChangeCrest(cmd),
        SetReplacement cmd => SetSquadronDesign(cmd),
        PaintYard cmd => PaintShips(cmd),
        SwapParts cmd => ExchangeParts(cmd),
        UndoRefit undoRefit => UndoShipRefit(undoRefit),
        ToggleOverheat ovh => ToggleModuleOverheat(ovh),
        BuyRepairPaste paste => PurchaseRepairPaste(paste),
        ApplyRepairPaste usePaste => UseRepairPaste(usePaste),
        SetShipDoctrine doc => ConfigureShipTactics(doc),
        SetFocusTarget focus => DesignateFocusTarget(focus),
        SetTacticalPause pause => ToggleTacticalPause(pause.Paused),
        SetHubSpecialization spec => ConfigureHubSpecialization(spec),
        DesignateCoreDepot core => SetCoreDepotFlag(core),
        ArmReinforcement arm => SetReinforcementArmed(arm),
        RecruitOfficer rec => HireOfficer(rec),
        SetCertifiedDuty qualification => RequireCertifiedDuty(qualification),
        AssignOfficer post => PostOfficer(post),
        RewardOfficer pay => PayOfficerBonus(pay),
        UnlockDoctrineRank docRank => AdvanceDoctrine(docRank),
        RespecDoctrines => ExecuteDoctrineRespec(),
        SetOperatingPolicy pol => ChangeOperatingPolicy(pol),
        IssueDirective dir => ExecuteDirective(dir),
        LaunchScanProbe probe => LaunchProbeSweep(probe),
        ResolveAnomaly anom => WorkAnomaly(anom),
        ResearchBlueprint bp => AdvanceBlueprintResearch(bp),
        DevelopBlueprint bp => InventHullBlueprint(bp),
        ActivateRelicTriumph relic => TriggerRelicTriumph(relic),
        EnforceStatusQuo peace => ForceStatusQuoPeace(peace),
        Ceasefire ceasefire => ProposeCeasefire(ceasefire),
        OfferVassalage vassal => EstablishVassalage(vassal),
        CharterBondedPassage passage => FundBondedPassage(passage),
        SetBorderAim aim => StartBorderAim(aim),
        WithdrawBorderAim withdrawAim => EndBorderAim(withdrawAim.Rival, settle: false),
        FileClaimWarrant fileWarrant => SubmitClaimWarrant(fileWarrant),
        WithdrawClaimWarrant withdrawWarrant => RevokeClaimWarrant(withdrawWarrant),
        SettleBorderAim settleAim => EndBorderAim(settleAim.Rival, settle: true),
        TriggerCommercialFlip flip => AttemptCommercialFlip(flip),
        CancelLimitOrder limit => CancelStandingLimitOrder(limit),
        SetPortSupplyPriority priority => SetSupplyPriority(priority),
        PlaceLimitOrder limit => RegisterLimitOrder(limit),
        ChooseCharterReward reward => SettleCharterReward(reward),
        AcknowledgeEnding ending => AcknowledgeCampaignEnding(ending),
        AcceptRelief relief => AcceptReliefHaul(relief),
        TollRefine toll => StartTollRefining(toll),
        StartLift lift => ScheduleLift(lift),
        OpenLift cmd => FractureLift(cmd.Sector),
        PressOre cmd => UsePress(cmd),
        ReclaimIce => RecoverFuel(),
        WorkDeposit cmd => WorkTap(cmd),
        MarkSeam cmd => MoveProbe(cmd),
        InstallMoonDrill drill => BuildMoonDrill(drill),
        TriggerCrisis crisis => StartCrisis(crisis),
        SetCrisisApproach approach => ChangeCrisisApproach(approach),
        CounterCrisisSector purge => PurgeCrisisSector(purge),
        AdvanceMegastructure mega => BuildMegastructureStage(mega),
        RespondToCrisis response => ResolveCorridorCrisis(response),
        SelectRatificationPath path => ExecuteRatificationPath(path),
        ChooseCouncilLicense license => GrantCouncilLicense(license),
        SetDrillSurfaceMode mode => ConfigureDrillSurface(mode),
        CollectDrillStock collect => TakeDrillStock(collect.Sector),
        ToggleTowAnchor => SwitchTowAnchor(),
        SetDirectionalScan scan => SelectSurveyMode(scan.Enabled),
        ToggleStowedTools => SwitchStowedTools(),
        SetFlagshipAutoRepair autoRepair => ToggleFlagshipAutoRepair(autoRepair.Enabled),
        RemoveBookmark pin => DeleteBookmark(pin.Id),
        DropBookmark bookmark => AddTacticalBookmark(bookmark),
        FleetOrderCommand fleet => ExecuteFleetOrder(fleet),
        ShipSystemsCommand systems => ExecuteShipSystems(systems),
        _ => ActionResult.Reject("Unknown instruction.")
    };
}
