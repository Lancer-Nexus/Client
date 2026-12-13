using System;
using System.Collections.Generic;
using System.Linq;
using LibreLancer.Data.Schema.Missions;

namespace LancerEdit.GameContent.MissionEditor;

public enum MissionTriggerKind
{
    Ship,
    Solar,
    Formation,
    NPC,
    Label,
    Loot,
    Objective,
    ObjList,
    Dialog
}

public record struct MissionTriggerLookup
{
    public readonly MissionTriggerKind Kind;
    public readonly string Nickname;

    public MissionTriggerLookup(MissionTriggerKind kind, String nickname)
    {
        Nickname = nickname;
        Kind = kind;
    }
}

public ref struct NodeLookups
{
    public MissionScriptDocument MissionIni;


    public MissionTriggerLookup[] Ships
    {
        get
        {
            if (_ships == null)
            {
                var ships = MissionIni.Ships.Keys;
                _ships = ships.Select(ship => new MissionTriggerLookup(MissionTriggerKind.Ship, ship)).ToArray();
            }
            return _ships;
        }
    }
    private MissionTriggerLookup[] _ships;

    public MissionTriggerLookup[] Solars
    {
        get
        {
            if (_solars == null)
            {
                var solars = MissionIni.Solars.Keys;
                _solars = solars.Select(solar => new MissionTriggerLookup(MissionTriggerKind.Solar, solar)).ToArray();
            }
            return _solars;
        }
    }
    private MissionTriggerLookup[] _solars;

    public MissionTriggerLookup[] ShipsAndSolars
    {
        get
        {
            if (_shipsAndSolars == null)
            {
                _shipsAndSolars = MissionIni.Ships.Keys
                    .Select(ship => new MissionTriggerLookup(MissionTriggerKind.Ship, ship))
                    .Concat(MissionIni.Solars.Keys
                        .Select(solar => new MissionTriggerLookup(MissionTriggerKind.Solar, solar)))
                    .OrderBy(item => item.Nickname)
                    .ToArray();
            }
            return _shipsAndSolars;
        }
    }
    private MissionTriggerLookup[] _shipsAndSolars;

    public MissionTriggerLookup[] Labels
    {
        get
        {
            if (_labels == null)
            {
                _labels = MissionIni.Ships.Values
                    .SelectMany(ship => ship.Labels)
                    .Distinct()
                    .Select(label => new MissionTriggerLookup(
                        MissionTriggerKind.Label,
                        label))
                    .ToArray();
            }

            return _labels;
        }
    }
    private MissionTriggerLookup[] _labels;

    public MissionTriggerLookup[] ShipsAndLabels
    {
        get
        {
            if (_shipsAndLabels == null)
            {
                _shipsAndLabels = Ships.Concat(Labels).ToArray();
            }
            return _shipsAndLabels;
        }
    }
    private MissionTriggerLookup[] _shipsAndLabels;

    public MissionTriggerLookup[] Objectives
    {
        get
        {
            if (_objectives == null)
            {
                _objectives = MissionIni.Objectives.Keys
                    .Select(objective => new MissionTriggerLookup(MissionTriggerKind.Objective, objective)).ToArray();
            }
            return _objectives;
        }
    }
    private MissionTriggerLookup[] _objectives;

    public MissionTriggerLookup[] Formations
    {
        get
        {
            if (_formations == null)
            {
                _formations = MissionIni.Formations.Keys
                    .Select(formation => new MissionTriggerLookup(MissionTriggerKind.Formation, formation)).ToArray();
            }
            return _formations;
        }
    }
    private MissionTriggerLookup[] _formations;

    public MissionTriggerLookup[] Loots
    {
        get
        {
            if (_loots == null)
            {
                _loots = MissionIni.Loots.Keys
                    .Select(loot => new MissionTriggerLookup(MissionTriggerKind.Loot, loot)).ToArray();
            }

            return _loots;
        }
    }
    private MissionTriggerLookup[] _loots;

    public MissionTriggerLookup[] ObjLists
    {
        get
        {
            if (_objLists == null)
            {
                _objLists = MissionIni.ObjLists.Keys
                    .Select(objList =>  new MissionTriggerLookup(MissionTriggerKind.ObjList, objList)).ToArray();
            }
            return _objLists;
        }
    }
    private MissionTriggerLookup[] _objLists;

    public MissionTriggerLookup[] Dialogs
    {
        get
        {
            if (_dialogs == null)
            {
                _dialogs = MissionIni.Dialogs.Keys
                    .Select(dialog => new MissionTriggerLookup(MissionTriggerKind.Dialog, dialog)).ToArray();
            }
            return _dialogs;
        }
    }
    private MissionTriggerLookup[] _dialogs;

    public MissionTriggerLookup[] ShipsSolarsAndLabels
    {
        get
        {
            return ShipsAndLabels.Concat(ShipsAndSolars).Distinct().ToArray();
        }
    }

    public MissionTriggerLookup[] ShipsSolarsWithPlayer
    {
        get
        {
            if (_shipsSolarsWithPlayer == null)
            {
                _shipsSolarsWithPlayer = ShipsAndSolars
                    .Append(new MissionTriggerLookup(
                        MissionTriggerKind.Ship, "Player"))
                    .Distinct()
                    .ToArray();
            }

            return _shipsSolarsWithPlayer;
        }
    }
    private MissionTriggerLookup[] _shipsSolarsWithPlayer;


}
