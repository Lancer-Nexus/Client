require 'childwindow'

local function chat_contact_item(text)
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
    local label = NewObject("TextBlock");
    label.Text = text;
    label.TextColor = GetColor("text");
    label.TextShadow = GetColor("black");
    label.TextSize = 8;
    label.HorizontalAlignment = HorizontalAlignment.Left;
    label.VerticalAlignment = VerticalAlignment.Center;
    label.X = 4;
    label.Width = 210;
    label.Height = 20;
    item.ItemA.Children.Add(label);
    return item;
}

class chathistory : chathistory_Designer with ChildWindow
{
	chathistory()
    {
        base();
        this.ChildWindowInit();
        this.Contacts = {};
        this.DisplayedContacts = {};
        this.ContactListKey = nil;
        this.ContactFilter = "";
        this.WhisperSelectionHandler = nil;
        this.ContactRefreshTimer = 0;
        this.FilterRefreshTimer = 0;
        this.Elements.close.OnClick(() => this.Close());
		this.Elements.contacts.OnSelectedIndexChanged(() => {
			local contact = this.DisplayedContacts[this.Elements.contacts.SelectedIndex + 1];
			if (contact == nil || contact.Get("characterId") <= 0) return;
			if (this.WhisperSelectionHandler != nil)
				this.WhisperSelectionHandler(contact.Get("characterId"));
			this.Close();
		});
		this.Elements.history.Chat = Game.GetChats();
		this.Elements.filter_world.OnClick(() => this.Elements.filter_world.Selected = this.Elements.history.Chat.ToggleChannel(1));
		this.Elements.filter_region.OnClick(() => this.Elements.filter_region.Selected = this.Elements.history.Chat.ToggleChannel(2));
		this.Elements.filter_guild.OnClick(() => this.Elements.filter_guild.Selected = this.Elements.history.Chat.ToggleChannel(3));
		this.Elements.filter_alliance.OnClick(() => this.Elements.filter_alliance.Selected = this.Elements.history.Chat.ToggleChannel(4));
		this.Elements.filter_party.OnClick(() => this.Elements.filter_party.Selected = this.Elements.history.Chat.ToggleChannel(5));
		this.Elements.filter_whisper.OnClick(() => this.Elements.filter_whisper.Selected = this.Elements.history.Chat.ToggleChannel(6));
		this.Elements.filter_world.Selected = this.Elements.history.Chat.IsChannelEnabled(1);
		this.Elements.filter_region.Selected = this.Elements.history.Chat.IsChannelEnabled(2);
		this.Elements.filter_guild.Selected = this.Elements.history.Chat.IsChannelEnabled(3);
		this.Elements.filter_alliance.Selected = this.Elements.history.Chat.IsChannelEnabled(4);
		this.Elements.filter_party.Selected = this.Elements.history.Chat.IsChannelEnabled(5);
		this.Elements.filter_whisper.Selected = this.Elements.history.Chat.IsChannelEnabled(6);
		this.UpdateContacts();
		this.Widget.OnUpdate((delta) => this.UpdateContactsTimer(delta));
    }

	SetWhisperSelectionHandler(handler) => this.WhisperSelectionHandler = handler;

	OnChildOpen() => this.UpdateContacts();

	UpdateContactsTimer(delta)
	{
		this.ContactRefreshTimer += delta;
		this.FilterRefreshTimer += delta;
		if (this.FilterRefreshTimer >= 0.2) {
			this.FilterRefreshTimer = 0;
			local filter = string.lower(this.Elements.contact_filter.CurrentText);
			if (filter != this.ContactFilter) {
				this.ContactFilter = filter;
				this.RenderContacts();
			}
		}
		if (this.ContactRefreshTimer >= 1) {
			this.ContactRefreshTimer = 0;
			this.UpdateContacts();
		}
	}

	UpdateContacts()
	{
		local contacts = Game.GetChatContacts();
		local key = "";
		for (index, contact in ipairs(contacts)) {
			key = key + tostring(contact.Get("characterId")) + ":" + contact.Get("name") + ":" + contact.Get("source") + ";";
		}
		if (key == this.ContactListKey) return;
		this.ContactListKey = key;
		this.Contacts = {};
		for (index, contact in ipairs(contacts)) {
			table.insert(this.Contacts, contact);
		}
		this.RenderContacts();
	}

	RenderContacts()
	{
		local filter = this.ContactFilter;
		local displayed = {};
		this.Elements.contacts.Children.Clear();
		for (index, contact in ipairs(this.Contacts)) {
			local name = contact.Get("name");
			if (filter == "" || string.find(string.lower(name), filter, 1, true) != nil) {
				this.Elements.contacts.Children.Add(chat_contact_item(name + " — " + contact.Get("source")));
				table.insert(displayed, contact);
			}
		}
		this.DisplayedContacts = displayed;
		if (this.Contacts[1] == nil) {
			this.Elements.contacts.Children.Add(chat_contact_item("Keine Kontakte aus Gilde, Party oder Whisper."));
		} else if (displayed[1] == nil) {
			this.Elements.contacts.Children.Add(chat_contact_item("Keine passenden Kontakte."));
		}
		this.Elements.contacts.SelectedIndex = -1;
	}
}
