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
        StepStrategicDiplomacyAndMarkets();
        StepLifts();
        StepEndgameCrisisAndMegastructures();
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
        AssignOfficer post => PostOfficer(post),
        RewardOfficer pay => PayOfficerBonus(pay),
        UnlockDoctrineRank docRank => AdvanceDoctrine(docRank),
        RespecDoctrines => ExecuteDoctrineRespec(),
        SetOperatingPolicy pol => ChangeOperatingPolicy(pol),
        IssueDirective dir => ExecuteDirective(dir),
        LaunchScanProbe probe => LaunchProbeSweep(probe),
        ResolveAnomaly anom => WorkAnomaly(anom),
        ResearchBlueprint bp => AdvanceBlueprintResearch(bp),
        ActivateRelicTriumph relic => TriggerRelicTriumph(relic),
        FileClaimWarrant warrant => SubmitClaimWarrant(warrant),
        EnforceStatusQuo peace => ForceStatusQuoPeace(peace),
        OfferVassalage vassal => EstablishVassalage(vassal),
        TriggerCommercialFlip flip => AttemptCommercialFlip(flip),
        PlaceLimitOrder limit => RegisterLimitOrder(limit),
        PostCollateralCourier courier => CreateCollateralCourier(courier),
        ResolveCollateralCourier settle => SettleCollateralCourier(settle),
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
        RatifyVictoryTrack victory => ClaimVictoryTrack(victory),
        DropBookmark bookmark => AddTacticalBookmark(bookmark),
        _ => ActionResult.Reject("Unknown instruction.")
    };
}
