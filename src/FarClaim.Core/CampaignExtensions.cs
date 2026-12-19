namespace FarClaim.Core;

public sealed partial class Campaign
{
    private void StepExtensions()
    {
        relayNeedCacheActive = true;
        void Stage(string name, Action<Campaign> action)
        {
            if (observer is null) { action(this); return; }
            var before = $"credits={Credits};ships={State.Ships.Count}";
            action(this);
            Observe("extension-stage", name, "", "Freehold", "", "", before,
                $"credits={Credits};ships={State.Ships.Count}");
        }
        if (observer is not null) Observe("extensions", "start", "", "strategic", "", "", $"tick={State.Tick}", "");
        Stage("overheat", static game =>
        {
            foreach (var ship in game.State.Ships)
                if (ship.Id != game.State.Flagship && ship.OverheatMask != 0)
                    game.StepShipOverheat(ship, 1f);
        });
        Stage("combined-arms", static game => game.StepCombinedArms());
        Stage("hubs-feeders", static game => game.StepHubsAndFeeders());
        Stage("governance", static game => game.StepGovernance());
        Stage("depot-tenders", static game => game.StepDepotTenders());
        Stage("relics", static game => game.MaintainRelics());
        Stage("relic-lab", static game => game.StepRelicLab());
        Stage("sensor-hubs", static game => game.StepSensorHubEvidence());
        Stage("opportunities", static game => game.StepOpportunities());
        Stage("branch-privileges", static game => game.StepBranchPrivileges());
        Stage("requisitions", static game => game.StepRequisitions());
        Stage("commercial-depth", static game => game.StepCommercialSystems());
        Stage("discovery-systems", static game => game.StepDiscoverySystems());
        Stage("institutions", static game => game.StepInstitutions());
        Stage("phase2-completion", static game => game.StepPhaseTwoSystems());
        Stage("phase3-completion", static game => game.StepPhaseThreeSystems());
        Stage("phase4-completion", static game => { if (game.HasPhaseFourState) game.StepPhaseFourSystems(); });
        Stage("phase5-completion", static game => game.StepPhaseFiveSystems());
        Stage("strategic", static game => game.StepStrategicDiplomacyAndMarkets());
        Stage("lifts", static game => game.StepLifts());
        Stage("endgame", static game => game.StepEndgameCrisisAndMegastructures());
        Stage("corridor-crises", static game => game.StepCorridorCrises());
        Stage("solvency", static game => game.StepCharterSolvency());
        Stage("relief", static game => game.StepReliefHaul());
        Stage("toll-refining", static game => game.StepTollRefining());
        Stage("renewing-deposits", static game => game.StepRenewingDeposits());
        Stage("fleet-orders", static game => game.StepFleetOrders());
        Stage("ship-systems", static game => game.StepShipSystems());
        relayNeedCacheActive = false;
        if (observer is not null) Observe("extensions", "end", "", "strategic", "", "", $"tick={State.Tick}", $"credits={Credits}");
    }

    private ActionResult ExecuteExtension(Command command) => command switch
    {
        CreateSquadron squad => CreateSquadronTemplate(squad),
        AssignSquadronLead lead => AssignSquadronLead(lead),
        ReassignLegacyOfficer reassign => ReassignOfficerForCompatibility(reassign.Officer),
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
        DispatchScout scout => RunScoutDispatch(scout),
        SetSensorFocus focus => SetSensorHubFocus(focus),
        SendGoodwillMission goodwill => SendGoodwillMission(goodwill.Target),
        StartRelicLab relicLab => StartRelicExperiment(relicLab),
        CancelRelicLab cancelRelicLab => CancelRelicExperiment(cancelRelicLab),
        AcceptOpportunity acceptOpp => AcceptOpportunityResponse(acceptOpp),
        CancelOpportunity cancelOpp => CancelOpportunityResponse(cancelOpp),
        ClaimBranchPrivilege claimPriv => ClaimBranchPrivilege(claimPriv.Branch),
        DeclineBranchPrivilege declinePriv => DeclineBranchPrivilege(declinePriv.Branch),
        SignAgreement signAgreement => SignSupplyAgreement(signAgreement),
        CancelAgreement cancelAgreement => CancelSupplyAgreement(cancelAgreement),
        PublishObservationReport publishReport => PublishTradeReport(publishReport),
        SellReport sellReport => SellTradeReportAction(sellReport),
        ActOnReport actReport => ActOnTradeReportAction(actReport),
        BindInsurance bindInsurance => BindInsuranceAction(bindInsurance),
        RecoverInsuredProperty recoverInsurance => SettleInsuranceRecoveryAction(recoverInsurance),
        VerifySite verifySite => VerifyDiscoverySiteAction(verifySite),
        ChooseSite chooseSite => ChooseDiscoveryOutcomeAction(chooseSite),
        WorkSite workSite => WorkDiscoverySiteAction(workSite),
        AbandonSite abandonSite => AbandonDiscoverySiteAction(abandonSite),
        RelocateArtifact relocateArtifact => RelocateArtifactAction(relocateArtifact),
        StartTechnology startTech => StartTechnologyAction(startTech),
        CancelTechnology cancelTech => CancelTechnologyAction(cancelTech),
        RecoverLostOfficer recoverOfficer => RecoverOfficerAction(recoverOfficer),
        RecruitSettlementWorkers recruitWorkers => RecruitSettlementLabor(recruitWorkers.Sector, recruitWorkers.Workers),
        TrainSettlementWorker trainWorker => TrainSettlementCrew(trainWorker.Sector),
        SignTreaty signTreaty => SignTreatyAction(signTreaty),
        PayRestitution restitution => SettleRestitutionAction(restitution),
        OrderCommission commission => OrderForeignCommissionAction(commission),
        CancelCommission cancelCommission => CancelForeignCommissionAction(cancelCommission),
        ConfigureDelegation delegation => SetDelegation(delegation),
        SelectAmbition ambition => SelectAmbitionAction(ambition),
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
        _ => ExecutePhaseCompletion(command)
    };
}
