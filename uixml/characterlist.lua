class characterlist : characterlist_Designer 
{
    characterlist()
    {
        base()
        var e = this.Elements;
        if (Game.GatewayEnabled()) {
            e.mainmenu.Strid = 0;
            e.mainmenu.InfoId = 0;
            e.mainmenu.Text = "QUIT";
        }
        e.listtable.SetData(Game.CharacterList());
        e.listtable.OnDoubleClick(() => this.LoadSelectedCharacter());
        e.newchar.OnClick(() => Game.RequestNewCharacter());
        e.loadchar.OnClick(() => this.LoadSelectedCharacter());
        e.deletechar.OnClick(() => Game.DeleteCharacter());
        e.serverlist.Visible = false;
		if (Game.GatewayCharacterSelection()) {
			e.newchar.Visible = false;
			e.deletechar.Visible = false;
		}
		this.Widget.OnEscape(() => this.GoBack());
        e.mainmenu.OnClick(() => this.ExitAnimation(() => {
            Game.StopNetworking();
            if (Game.GatewayEnabled()) Game.Exit();
            else OpenScene("mainmenu");
        }));
    }
    
    //TODO: Animate out
    ExitAnimation(f) => f();

	GoBack()
	{
		this.ExitAnimation(() => {
            Game.StopNetworking();
            if (Game.GatewayEnabled()) Game.Exit();
            else OpenScene("serverlist");
        });
	}
    
    Update()
    {
        var scn = this.Elements;
        var cl = Game.CharacterList();
		scn.loadchar.Enabled = Game.GatewayCharacterSelection()
			? Game.CanLoadSelectedCharacter()
			: cl.ValidSelection();
	    scn.deletechar.Enabled = cl.ValidSelection();
    }

	CharacterList()
	{
		if (this.connecting != nil) {
			this.connecting.Close();
			this.connecting = nil;
		}
		this.Elements.newchar.Visible = true;
		this.Elements.deletechar.Visible = true;
		if (Game.SelectCharacterToLoad()) Game.LoadCharacter();
	}

	LoadSelectedCharacter()
	{
		if (Game.GatewayCharacterSelection()) {
			this.connecting = new connecting();
			OpenModal(this.connecting);
		}
		Game.LoadCharacter();
	}

	GatewayCharacterUnavailable()
	{
		if (this.connecting != nil) {
			this.connecting.Close();
			this.connecting = nil;
		}
		local prompt = new popup(0, STRID_DISCONNECT, "ok");
		prompt.Elements.contents.SetString("This character has no known system assignment or could not be placed. No game instance was joined.");
		OpenModal(prompt);
	}
    
    OpenNewCharacter()
    {
        OpenModal(new textentry((r,n,i) => this.CreateCharacter(r,n,i), StringFromID(STRID_NEW_CHARACTER)));
    }
    
    CreateCharacter(result, name, index)
    {
        if(result == 'ok') Game.NewCharacter(name, index, () => {
			OpenModal(new popup(0, STRID_NAME_TAKEN, "ok"));
		});
    }

	SelectCharFailure()
	{
		OpenModal(new popup(0, STRID_ALREADY_LOGGED_IN, "ok"));
	}
    
    Disconnect()
    {
        OpenModal(new popup(0, STRID_DISCONNECT, "ok", () => this.ExitAnimation(() => OpenScene("mainmenu"))));
    }
}

