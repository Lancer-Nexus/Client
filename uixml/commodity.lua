require 'childwindow.lua'
require 'goods.lua'
local CargoMeter = require 'cargometer.lua'

local function get_max_amount(item)
{
    return Game.Trader.GetPurchaseLimit(item)
}

class commodity : commodity_Designer with ChildWindow
{
	commodity(kind)
	{
		this.PreviewPrice = 0;
		this.PreviewItem = nil;
		this.PreviewSide = nil;
		this.PreviewQuote = nil;
		this.PreviewQuoteKey = nil;
		this.PreviewQuoteSequence = 0;
		this.PreviewQuotePending = false;
		this.PreviewQuoteDelay = 0;
		base();
		this.ChildWindowInit();
		Game.Trader.OnUpdateInventory(() => this.construct_inventory());
		local e = this.Elements;
		this.CargoMeter = CargoMeter.Create(e.cargo_space_panel);
		e.cargo_space_panel.OnUpdate(() => this.update_cargo_meter());
		this.categories = {
			weapons = e.category_weapons,
			ammo = e.category_ammo,
			internal = e.category_internal,
			external = e.category_external
		};

		if (kind == "commodity") {
			this.change_category("commodity")
			e.inv_categories.Visible = false
		} else {
			this.change_category("weapons")
		}

		e.category_weapons.OnClick(() => this.change_category("weapons"))
		e.category_ammo.OnClick(() => this.change_category("ammo"))
		e.category_internal.OnClick(() => this.change_category("internal"))
		e.category_external.OnClick(() => this.change_category("external"))

		e.inv_list.OnSelectedIndexChanged(() => {
			this.set_buysell("sell")
			this.set_preview(this.PlayerGoods[e.inv_list.SelectedIndex + 1], "sell")
			PlaySound('ui_item_select')
			e.tr_list.SelectedIndex = -1
			this.setinfocard(this.PlayerGoods[e.inv_list.SelectedIndex + 1])
		});
		e.tr_list.OnSelectedIndexChanged(() => {
			this.set_buysell("buy")
			this.set_preview(this.TraderGoods[e.tr_list.SelectedIndex + 1], "buy")
			PlaySound('ui_item_select')
			e.inv_list.SelectedIndex = -1
			this.setinfocard(this.TraderGoods[e.tr_list.SelectedIndex + 1])
		});

		e.close.OnClick(() => this.Close());

		e.btn_buysell.OnClick(() => {
			if (Game.Trader.DynamicMarketV1Enabled) {
				local quote = this.PreviewQuote;
				local item = this.PreviewItem;
				local count = math.floor(e.quantitySlider.Value);
				local sell = this.PreviewSide == "sell";
				if (item == nil || quote == nil ||
					!Game.Trader.IsMarketQuoteValid(quote, item.Good, count, sell))
					return;
				if (sell) {
					local doUpdate = count < item.Count;
					Game.Trader.SellQuoted(item, count, quote, (success) => {
						if (success) {
							if (doUpdate) this.set_preview(this.PlayerGoods[e.inv_list.SelectedIndex + 1], "sell");
							else this.set_buysell("hidden");
							PlaySound('ui_receive_money');
						} else this.invalidate_market_quote();
					});
				} else {
					Game.Trader.BuyQuoted(item.Good, count, quote, (success) => {
						if (success) {
							this.set_preview(this.TraderGoods[e.tr_list.SelectedIndex + 1], "buy");
							PlaySound('ui_buy_commodity');
						} else this.invalidate_market_quote();
					});
				}
				return;
			}
			if (this.BuyState == "buy") {
				Game.Trader.Buy(this.TraderGoods[e.tr_list.SelectedIndex + 1].Good, e.quantitySlider.Value, () => {
					this.set_preview(this.TraderGoods[e.tr_list.SelectedIndex + 1], "buy")
					PlaySound('ui_buy_commodity')
				});
			} elseif (this.BuyState == "sell") {
				local doUpdate = e.quantitySlider.Value < this.PlayerGoods[e.inv_list.SelectedIndex + 1].Count;
				Game.Trader.Sell(this.PlayerGoods[e.inv_list.SelectedIndex + 1], e.quantitySlider.Value, () => {
					if (doUpdate) 
						this.set_preview(this.PlayerGoods[e.inv_list.SelectedIndex + 1], "sell");
					else
						this.set_buysell("hidden");
					PlaySound('ui_receive_money')
				});
			}
		});

		this.set_buysell("hidden")
		e.item_preview.OnUpdate((delta) => this.PreviewUpdate(delta));
		
	}
	setinfocard(good)
	{
		local e = this.Elements
		e.item_infocard.Visible = false
		e.item_infocards.Visible = false
		e.item_infocard1.Infocard = nil
		e.item_infocard_stats.Infocard = nil
		if (good.IdsInfo != 0) {
			local stats = Game.GetEquipmentStats(good)
			if (stats != nil) {
				e.item_infocards.Visible = true
				e.item_infocard1.Infocard = GetInfocard(good.IdsInfo)
				e.item_infocard_stats.SetColumnInfocards(stats[1], stats[2])
			} else {
				e.item_infocard.Visible = true
				e.item_infocard.Infocard = GetInfocard(good.IdsInfo)
			}
		} elseif (good.IdsHardpointDescription != 0) {
			e.item_infocard.Visible = true
			e.item_infocard.SetString(StringFromID(good.IdsHardpointDescription));
		}
	}

	// Update the buy/sell button to be buy, sell, or invisible (no selection)
	set_buysell(state, strid)
	{
		local x = this.Elements.btn_buysell
		local container = this.Elements.buysell_controls
		local err = this.Elements.error_text
		local iprev = this.Elements.item_preview
		this.BuyState = state

		switch(state) {
			case "buy":
				x.Enabled = true;
				x.Strid = STRID_BUY;
				x.Style =  GetStyle("trader_buy");
				container.Visible = true;
				err.Visible = false;
				iprev.Visible = true;
				break;
			case "sell":
				x.Enabled = true;
				x.Strid = STRID_SELL;
				x.Style = GetStyle("trader_sell");
				container.Visible = true;
				err.Visible = false;
				iprev.Visible = true;
				break;
			case "error":
				this.invalidate_market_quote();
				container.Visible = false;
				err.SetString(StringFromID(strid), "$Normal", 26)
				iprev.Visible = true
				err.Visible = true
				break;
			default:
				this.invalidate_market_quote();
				container.Visible = false;
				err.Visible = false;
				iprev.Visible = false;
				break;
		}
	}

	construct_inventory()
	{
		local e = this.Elements;
		this.PlayerGoods = Game.Trader.GetPlayerGoods(this.category, false);
		e.inv_list.Children.Clear();
		for (item in this.PlayerGoods) {
			local li = good_list_item(item, "sell", false, () => {
				Game.Trader.ProcessMount(item, (result) => {
					if (result == "mount") {
						PlaySound('ui_equip_mount01');
						PlayVoiceLine("NNVoice", "mounted");
					}
					if(result == "unmount") PlaySound("ui_equip_mount02");
				})
			});
			e.inv_list.Children.Add(li);
		}
		local str = StringFromID(STRID_CREDITS) + NumberToStringCS(Game.GetCredits(), "N0");
		e.credits_text.Text = str
		if (this.BuyState == "sell" && this.PlayerGoods.length == 0) {
			this.set_buysell("hidden");
		}
		e.inv_list.SelectedIndex = e.inv_list.SelectedIndex; //refresh after list change
	}

	change_category(category)
	{
		local e = this.Elements
		this.category = category
		e.inv_list.SelectedIndex = -1
		e.tr_list.SelectedIndex = -1
		this.set_buysell("hidden")
		this.construct_inventory()
		this.TraderGoods = Game.Trader.GetTraderGoods(category)
		e.tr_list.Children.Clear()
		for (item in this.TraderGoods) {
			local item = good_list_item(item, "buy", false)
			e.tr_list.Children.Add(item)
		}
		for (cat, button in pairs(this.categories)) {
			button.Selected = (cat == category)
		}
	}

	update_cargo_meter()
	{
		local previewVolume = 0;
		local previewInside = false;
		if(this.BuyState == "buy") {
			local index = this.Elements.tr_list.SelectedIndex;
			if(index != nil && index >= 0 && index < this.TraderGoods.length) {
				local item = this.TraderGoods[index + 1];
				previewVolume = item.Volume * math.floor(this.Elements.quantitySlider.Value);
			}
		} elseif (this.BuyState == "sell") {
			local index = this.Elements.inv_list.SelectedIndex;
			if(index != nil && index >= 0 && index < this.PlayerGoods.length) {
				local item = this.PlayerGoods[index + 1];
				previewVolume = item.Volume * math.floor(this.Elements.quantitySlider.Value);
				previewInside = true;
			}
		}
		CargoMeter.Update(
			this.CargoMeter,
			Game.Trader.GetHoldSize(),
			Game.Trader.GetUsedHoldSpace(),
			previewVolume,
			previewInside
		);
	}

	invalidate_market_quote()
	{
		this.PreviewQuote = nil;
		this.PreviewQuotePending = false;
		this.PreviewQuoteKey = nil;
		this.PreviewQuoteSequence = this.PreviewQuoteSequence + 1;
		this.PreviewQuoteDelay = 0;
		this.Elements.btn_buysell.Enabled = false;
	}

	update_market_quote(delta)
	{
		if (!Game.Trader.DynamicMarketV1Enabled || this.PreviewItem == nil ||
			(this.PreviewSide != "buy" && this.PreviewSide != "sell") || this.BuyState != this.PreviewSide)
			return;
		local count = math.floor(this.Elements.quantitySlider.Value);
		local sell = this.PreviewSide == "sell";
		local item = this.PreviewItem;
		local key = item.Good + ":" + tostring(count) + ":" + tostring(sell) + ":" + tostring(item.ID);
		if (key != this.PreviewQuoteKey) {
			this.PreviewQuoteSequence = this.PreviewQuoteSequence + 1;
			this.PreviewQuoteKey = key;
			this.PreviewQuote = nil;
			this.PreviewQuotePending = false;
			this.PreviewQuoteDelay = 0.2;
			this.Elements.btn_buysell.Enabled = false;
		}
		if (this.PreviewQuote != nil &&
			!Game.Trader.IsMarketQuoteValid(this.PreviewQuote, item.Good, count, sell)) {
			this.PreviewQuote = nil;
			this.PreviewQuotePending = false;
			this.PreviewQuoteDelay = 0;
		}
		if (this.PreviewQuotePending || this.PreviewQuote != nil)
			return;
		this.PreviewQuoteDelay = this.PreviewQuoteDelay - delta;
		if (this.PreviewQuoteDelay > 0)
			return;
		this.PreviewQuotePending = true;
		local sequence = this.PreviewQuoteSequence;
		Game.Trader.ReadMarketQuote(item.Good, count, sell, item.ID, (quote) => {
			if (sequence != this.PreviewQuoteSequence)
				return;
			this.PreviewQuotePending = false;
			if (quote != nil && Game.Trader.IsMarketQuoteValid(quote, item.Good, count, sell)) {
				this.PreviewQuote = quote;
				local canTrade = sell || Game.Trader.GetMarketQuoteTotalPrice(quote) <= Game.GetCredits();
				this.Elements.btn_buysell.Enabled = canTrade;
			} else {
				this.PreviewQuoteDelay = 1.0;
			}
		});
	}

	PreviewUpdate(delta)
	{
		local e = this.Elements;
		e.quantity_label.Text = tostring(e.quantitySlider.Value);
		if (Game.Trader.DynamicMarketV1Enabled) {
			this.update_market_quote(delta);
			if (this.PreviewQuote != nil) {
				e.unit_price.Text = StringFromID(STRID_CREDIT_SIGN) +
					NumberToStringCS(Game.Trader.GetMarketQuoteUnitPrice(this.PreviewQuote), "N0");
				local prefix = this.PreviewSide == "sell" ? StringFromID(STRID_ADD_CREDITS) : StringFromID(STRID_NEG_CREDITS);
				e.price_total.Text = prefix + NumberToStringCS(
					Game.Trader.GetMarketQuoteTotalPrice(this.PreviewQuote), "N0");
			} else {
				e.unit_price.Text = "—";
				e.price_total.Text = "—";
			}
		} else {
			local prefix = this.BuyState == "sell" ? StringFromID(STRID_ADD_CREDITS) : StringFromID(STRID_NEG_CREDITS);
			e.price_total.Text = prefix + NumberToStringCS(math.floor(e.quantitySlider.Value) * this.PreviewPrice, "N0");
		}
	}

	set_preview(item,state)
	{
	    local maxAmount = get_max_amount(item);
		this.PreviewItem = item;
		this.PreviewSide = state;
		this.PreviewQuote = nil;
		this.PreviewQuoteKey = nil;
		this.PreviewQuotePending = false;
		this.PreviewQuoteDelay = 0;
		this.PreviewQuoteSequence = this.PreviewQuoteSequence + 1;

		if(state == "buy" && !Game.HasShip())
			this.set_buysell("error", STRID_NO_SHIP);
		elseif (state == "buy" && !Game.Trader.DynamicMarketV1Enabled && item.Price > Game.GetCredits())
			this.set_buysell("error", STRID_INSUFFICIENT_CREDITS);
		elseif (state == "buy" && maxAmount == 0)
			this.set_buysell("error", STRID_INSUFFICIENT_SPACE);
		elseif (item.Price == 0 && !Game.Trader.DynamicMarketV1Enabled)
			this.set_buysell("hidden");

		local x = this.Elements.item_preview;
		local e = this.Elements;
		local preview = good_list_item(item, state, true)
		this.PreviewPrice = item.Price
		x.Children.Clear()
		preview.Width = x.Width
		preview.Height = x.Height
		preview.X = 0
		preview.Y = 0
		preview.Enabled = false
		x.Children.Add(preview)
		e.quantitySlider.Min = 1
		if(state == "sell") maxAmount = item.Count;
		if(Game.Trader.DynamicMarketV1Enabled) maxAmount = math.min(maxAmount, 1000000);
		if(!item.Combinable) maxAmount = 1;
		e.quantitySlider.Visible = (maxAmount > 1)
		e.quantitySlider.Max = maxAmount
		e.quantitySlider.Value = e.quantitySlider.Max
		e.quantitySlider.Smooth = false
		if (Game.Trader.DynamicMarketV1Enabled) {
			e.unit_price.Text = "—";
			e.price_total.Text = "—";
			e.btn_buysell.Enabled = false;
		} else {
			e.unit_price.Text = StringFromID(STRID_CREDIT_SIGN) + NumberToStringCS(item.Price, "N0")
		}
		this.update_cargo_meter()
	}
}
