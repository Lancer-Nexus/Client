require 'childwindow.lua'

local function social_list_item(text, kind, detail)
{
    local item = NewObject("ListItem");
    item.Border = NewObject("UiRenderable");
    local border = NewObject("DisplayWireBorder");
    border.Color = GetColor("text");
    item.Border.AddElement(border);
    item.HoverBorder = NewObject("UiRenderable");
    border = NewObject("DisplayWireBorder");
    border.Color = GetColor("slow_blue_yellow");
    item.HoverBorder.AddElement(border);
    item.SelectedBorder = NewObject("UiRenderable");
    border = NewObject("DisplayWireBorder");
    border.Color = GetColor("yellow");
    item.SelectedBorder.AddElement(border);
    item.ItemA = NewObject("Panel");
    item.ItemA.Width = 620;
    item.ItemA.Height = 19;
    local accent = NewObject("Panel");
    accent.X = 1;
    accent.Y = 4;
    accent.Width = 3;
    accent.Height = 11;
    local accentColor = kind == "character" ? "color_friendly" :
        ((kind == "guild_invitation" || kind == "alliance_invitation") ? "yellow" : "slow_blue_yellow");
    accent.Background = NewObject("UiRenderable");
    local accentFill = NewObject("DisplayColor");
    accentFill.Color = GetColor(accentColor);
    accent.Background.AddElement(accentFill);
    item.ItemA.Children.Add(accent);

    local iconPaths = {
        character = "INTERFACE/LANCERNEXUS/ROSTER-ICON.PNG",
        guild = "INTERFACE/LANCERNEXUS/GUILD-LIST-ICON.PNG",
        alliance = "INTERFACE/LANCERNEXUS/ALLIANCE-LIST-ICON.PNG",
        guild_invitation = "INTERFACE/LANCERNEXUS/INVITATION-LIST-ICON.PNG",
        alliance_invitation = "INTERFACE/LANCERNEXUS/INVITATION-LIST-ICON.PNG",
        guild_summary = "INTERFACE/LANCERNEXUS/GUILD-LIST-ICON.PNG",
        alliance_summary = "INTERFACE/LANCERNEXUS/ALLIANCE-LIST-ICON.PNG"
    };
    local iconPath = iconPaths[kind];
    if (iconPath != nil) {
        local icon = NewObject("ImageFile");
        icon.Path = iconPath;
        icon.X = 9;
        icon.Y = 1;
        icon.Width = 20;
        icon.Height = 17;
        item.ItemA.Children.Add(icon);
    }

    local label = NewObject("TextBlock");
    label.Text = text;
    label.TextColor = GetColor("text");
    label.TextShadow = GetColor("black");
    label.TextSize = 9;
    label.HorizontalAlignment = HorizontalAlignment.Left;
    label.VerticalAlignment = VerticalAlignment.Center;
    label.X = 38;
    label.Width = 470;
    label.Height = 19;
    item.ItemA.Children.Add(label);
    if (detail != nil && detail != "") {
        local badge = NewObject("TextBlock");
        badge.Text = detail;
        badge.TextColor = kind == "guild_invitation" || kind == "alliance_invitation"
            ? GetColor("yellow") : GetColor("slow_blue_yellow");
        badge.TextShadow = GetColor("black");
        badge.TextSize = 8;
        badge.HorizontalAlignment = HorizontalAlignment.Right;
        badge.VerticalAlignment = VerticalAlignment.Center;
        badge.X = 520;
        badge.Width = 88;
        badge.Height = 16;
        item.ItemA.Children.Add(badge);
    }
    return item;
}

class socialmanager : socialmanager_Designer with ChildWindow
{
    socialmanager()
    {
        base();
        this.ChildWindowInit();
        local e = this.Elements;
        e.close.OnClick(() => this.Close());
        e.refresh.OnClick(() => Game.RefreshSocial());
        this.SelectedInvitationKind = nil;
        this.SelectedInvitationIncoming = false;
        e.guild_accept.Visible = false;
        e.guild_decline.Visible = false;
        e.alliance_accept.Visible = false;
        e.alliance_decline.Visible = false;
        e.social_list.OnSelectedIndexChanged(() => {
            local selection = this.SocialSelections[e.social_list.SelectedIndex + 1];
            if (selection == nil) return;
            this.SelectedInvitationKind = nil;
            this.SelectedInvitationIncoming = false;
            e.guild_accept.Visible = false;
            e.guild_decline.Visible = false;
            e.alliance_accept.Visible = false;
            e.alliance_decline.Visible = false;
            if (selection.kind == "guild_invitation" || selection.kind == "alliance_invitation") {
                e.invitation_id.CurrentText = selection.id;
                this.SelectedInvitationKind = selection.kind;
                this.SelectedInvitationIncoming = selection.incoming;
                if (selection.kind == "guild_invitation") {
                    e.guild_accept.Visible = selection.incoming;
                    e.guild_decline.Visible = selection.incoming;
                    e.invitation_label.Text = selection.incoming ? "Eingehende Gildeneinladung ausgewählt" : "Ausgehende Gildeneinladung ausgewählt";
                } else {
                    e.alliance_accept.Visible = selection.incoming;
                    e.alliance_decline.Visible = selection.incoming;
                    e.invitation_label.Text = selection.incoming ? "Eingehende Allianzeinladung ausgewählt" : "Ausgehende Allianzeinladung ausgewählt";
                }
            } else if (selection.kind == "character") {
                e.character_id.CurrentText = tostring(selection.id);
            } else if (selection.kind == "guild") {
                e.alliance_guild_id.CurrentText = selection.id;
            }
        });
        e.guild_create.OnClick(() => Game.CreateSocialGuild(e.guild_name.CurrentText, e.guild_tag.CurrentText));
        e.guild_invite.OnClick(() => {
            local id = tonumber(e.character_id.CurrentText);
            if (id != nil && id > 0) Game.InviteSocialCharacter(id);
        });
        e.guild_remove.OnClick(() => this.WithCharacterId((id) => Game.RemoveSocialGuildMember(id)));
        e.guild_member.OnClick(() => this.WithCharacterId((id) => Game.SetSocialGuildRole(id, 1)));
        e.guild_officer.OnClick(() => this.WithCharacterId((id) => Game.SetSocialGuildRole(id, 2)));
        e.guild_transfer.OnClick(() => this.WithCharacterId((id) => Game.TransferSocialGuildLeadership(id)));
        e.guild_leave.OnClick(() => Game.LeaveSocialGuild());
        e.guild_disband.OnClick(() => Game.DisbandSocialGuild());
        e.alliance_create.OnClick(() => Game.CreateSocialAlliance(e.alliance_create_name.CurrentText));
        e.alliance_invite.OnClick(() => {
            if (e.alliance_guild_id.CurrentText != "") Game.InviteSocialGuild(e.alliance_guild_id.CurrentText);
        });
        e.alliance_transfer.OnClick(() => {
            if (e.alliance_guild_id.CurrentText != "") Game.TransferSocialAllianceLeadership(e.alliance_guild_id.CurrentText);
        });
        e.alliance_remove.OnClick(() => {
            if (e.alliance_guild_id.CurrentText != "") Game.RemoveSocialAllianceGuild(e.alliance_guild_id.CurrentText);
        });
        e.alliance_leave.OnClick(() => Game.LeaveSocialAlliance());
        e.alliance_disband.OnClick(() => Game.DisbandSocialAlliance());
        e.guild_accept.OnClick(() => {
            if (this.SelectedInvitationKind == "guild_invitation" && this.SelectedInvitationIncoming && e.invitation_id.CurrentText != "")
                Game.RespondSocialGuildInvite(e.invitation_id.CurrentText, true);
        });
        e.guild_decline.OnClick(() => {
            if (this.SelectedInvitationKind == "guild_invitation" && this.SelectedInvitationIncoming && e.invitation_id.CurrentText != "")
                Game.RespondSocialGuildInvite(e.invitation_id.CurrentText, false);
        });
        e.alliance_accept.OnClick(() => {
            if (this.SelectedInvitationKind == "alliance_invitation" && this.SelectedInvitationIncoming && e.invitation_id.CurrentText != "")
                Game.RespondSocialAllianceInvite(e.invitation_id.CurrentText, true);
        });
        e.alliance_decline.OnClick(() => {
            if (this.SelectedInvitationKind == "alliance_invitation" && this.SelectedInvitationIncoming && e.invitation_id.CurrentText != "")
                Game.RespondSocialAllianceInvite(e.invitation_id.CurrentText, false);
        });
        this.PollTimer = 0;
        this.LastSocialListKey = nil;
        this.SocialSelections = {};
        this.Widget.OnUpdate((delta) => this.UpdateSocial(delta));
    }

    WithCharacterId(action)
    {
        local id = tonumber(this.Elements.character_id.CurrentText);
        if (id != nil && id > 0) action(id);
    }

    GuildRoleName(role)
    {
        if (role == 3) return "Leitung";
        if (role == 2) return "Offizier";
        if (role == 1) return "Mitglied";
        return "Unbekannt";
    }

    OnChildOpen()
    {
        Game.RefreshSocial();
        this.UpdateView();
    }

    UpdateSocial(delta)
    {
        this.PollTimer += delta;
        if (this.PollTimer >= 0.2) {
            this.PollTimer = 0;
            this.UpdateView();
        }
    }

    UpdateView()
    {
        local e = this.Elements;
        local state = Game.GetSocialView();
        if (!state.Get("available")) {
            e.status.Text = state.Get("identityAvailable")
                ? "Dieses Gateway hat die Gilden-/Allianzfunktion noch nicht freigeschaltet."
                : "Gildenverwaltung benötigt eine Gateway-Figur im Nexus-Verbund.";
            e.guild_create_panel.Visible = false;
            e.guild_manage_panel.Visible = false;
            e.alliance_panel.Visible = false;
            e.social_list.Children.Clear();
            this.LastSocialListKey = nil;
            return;
        }
        local guildId = state.Get("guildId");
        local allianceId = state.Get("allianceId");
        local role = state.Get("guildRole");
        local allianceLeader = false;
        local allianceGuilds = state.Get("allianceGuilds");
        if (allianceGuilds != nil) {
            for (index, memberGuild in ipairs(allianceGuilds)) {
                if (memberGuild.Get("guildId") == guildId && memberGuild.Get("leader")) {
                    allianceLeader = true;
                    break;
                }
            }
        }
        e.guild_create_panel.Visible = guildId == "";
        e.guild_manage_panel.Visible = guildId != "";
        e.alliance_panel.Visible = guildId != "";
        if (guildId != "") {
            local memberCount = 0;
            local currentMembers = state.Get("members");
            if (currentMembers != nil) {
                for (index, member in ipairs(currentMembers)) { memberCount += 1; }
            }
            e.guild_context.Text = "ROLLE: " + this.GuildRoleName(role) +
                "  ·  " + tostring(memberCount) + " PILOTEN";
            local contextGuildCount = 0;
            if (allianceGuilds != nil) {
                for (index, memberGuild in ipairs(allianceGuilds)) { contextGuildCount += 1; }
            }
            e.alliance_context.Text = allianceId == ""
                ? "NOCH KEINER ALLIANZ ANGESCHLOSSEN"
                : "VERBUNDEN  ·  " + tostring(contextGuildCount) + " GILDEN";
        }
        e.alliance_create.Visible = guildId != "" && allianceId == "" && role == 3;
        e.alliance_create_name.Visible = guildId != "" && allianceId == "" && role == 3;
        e.alliance_create_label.Visible = guildId != "" && allianceId == "" && role == 3;
        e.alliance_guild_label.Visible = allianceId != "" && allianceLeader;
        e.alliance_guild_id.Visible = allianceId != "" && allianceLeader;
        e.alliance_invite.Visible = allianceId != "" && allianceLeader;
        e.alliance_transfer.Visible = allianceId != "" && allianceLeader;
        e.alliance_remove.Visible = allianceId != "" && allianceLeader;
        e.alliance_leave.Visible = allianceId != "" && !allianceLeader;
        e.alliance_disband.Visible = allianceId != "" && allianceLeader;
        e.guild_leave.Visible = guildId != "" && role != 3;
        e.guild_disband.Visible = guildId != "" && role == 3;
        e.guild_invite.Visible = guildId != "" && role >= 2;
        e.guild_remove.Visible = guildId != "" && role >= 2;
        e.guild_member.Visible = guildId != "" && role == 3;
        e.guild_officer.Visible = guildId != "" && role == 3;
        e.guild_transfer.Visible = guildId != "" && role == 3;

        local members = state.Get("members");
        local guildInvitations = state.Get("guildInvitations");
        local allianceGuilds = state.Get("allianceGuilds");
        local allianceInvitations = state.Get("allianceInvitations");
        local listKey = guildId + ":" + tostring(state.Get("guildRevision")) + ":" +
            allianceId + ":" + tostring(state.Get("allianceRevision"));
        if (guildInvitations != nil) {
            for (index, invite in ipairs(guildInvitations)) {
                listKey = listKey + ":gi:" + invite.Get("invitationId");
            }
        }
        if (allianceInvitations != nil) {
            for (index, invite in ipairs(allianceInvitations)) {
                listKey = listKey + ":ai:" + invite.Get("invitationId");
            }
        }
        if (allianceGuilds != nil) {
            for (index, memberGuild in ipairs(allianceGuilds)) {
                listKey = listKey + ":ag:" + memberGuild.Get("guildId") + ":" + tostring(memberGuild.Get("memberCount"));
            }
        }
        if (listKey != this.LastSocialListKey) {
            this.LastSocialListKey = listKey;
            this.SocialSelections = {};
            e.social_list.Children.Clear();
            local addRow = (text, kind, id, incoming, detail) => {
                e.social_list.Children.Add(social_list_item(text, kind, detail));
                table.insert(this.SocialSelections, { kind = kind, id = id, incoming = incoming });
            };
            addRow("GILDE", "section", "");
            if (guildId == "") {
                addRow("Du gehörst noch keiner Gilde an. Eine Gilde kann unten gegründet werden.", "info", "");
            } else {
                addRow("[" + state.Get("guildTag") + "] " + state.Get("guildName"), "guild_summary", "", false, this.GuildRoleName(role));
                if (members != nil) {
                    for (index, member in ipairs(members)) {
                        addRow(member.Get("name"), "character", member.Get("characterId"), false,
                            this.GuildRoleName(member.Get("role")));
                    }
                }
            }
            if (guildInvitations != nil) {
                local hasGuildInvitations = false;
                for (index, invite in ipairs(guildInvitations)) { hasGuildInvitations = true; break; }
                if (hasGuildInvitations) {
                addRow("  Gildeneinladungen", "section", "");
                for (index, invite in ipairs(guildInvitations)) {
                    local direction = invite.Get("incoming") ? "Eingehend: " : "Ausgehend: ";
                    addRow(direction + invite.Get("otherName"), "guild_invitation",
                        invite.Get("invitationId"), invite.Get("incoming"), invite.Get("incoming") ? "EINGEHEND" : "AUSGEHEND");
                }
                }
            }
            addRow("ALLIANZ", "section", "");
            local allianceGuildCount = 0;
            if (allianceGuilds != nil) {
                for (index, memberGuild in ipairs(allianceGuilds)) {
                    allianceGuildCount += 1;
                }
            }
            if (allianceId == "") {
                addRow("Noch keiner Allianz angeschlossen.", "info", "");
            } else {
                addRow(state.Get("allianceName"), "alliance_summary", "", false, tostring(allianceGuildCount) + " GILDEN");
                if (allianceGuilds != nil) {
                    for (index, memberGuild in ipairs(allianceGuilds)) {
                        addRow("[" + memberGuild.Get("tag") + "] " + memberGuild.Get("name"),
                            "guild", memberGuild.Get("guildId"), false,
                            tostring(memberGuild.Get("memberCount")) + " SPIELER" + (memberGuild.Get("leader") ? " · LEITUNG" : ""));
                    }
                }
            }
            if (allianceInvitations != nil) {
                local hasAllianceInvitations = false;
                for (index, invite in ipairs(allianceInvitations)) { hasAllianceInvitations = true; break; }
                if (hasAllianceInvitations) {
                addRow("  Allianzeinladungen", "section", "");
                for (index, invite in ipairs(allianceInvitations)) {
                    local direction = invite.Get("incoming") ? "Eingehend: " : "Ausgehend: ";
                    addRow(direction + invite.Get("otherGuildName"), "alliance_invitation",
                        invite.Get("invitationId"), invite.Get("incoming"), invite.Get("incoming") ? "EINGEHEND" : "AUSGEHEND");
                }
                }
            }
            e.social_list.SelectedIndex = -1;
            this.SelectedInvitationKind = nil;
            this.SelectedInvitationIncoming = false;
            e.invitation_label.Text = "EINLADUNG AUSWÄHLEN";
            e.invitation_id.CurrentText = "";
            e.guild_accept.Visible = false;
            e.guild_decline.Visible = false;
            e.alliance_accept.Visible = false;
            e.alliance_decline.Visible = false;
        }
        e.status.Text = state.Get("busy") ? "Aktion läuft …" : state.Get("message");
    }
}
