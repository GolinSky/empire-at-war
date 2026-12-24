using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEngine.UIElements;

namespace EmpireAtWar.Editor.Balance
{
    // Squadron deployments: every carrier's and station's hangar bays as one table each. Values are draft fields;
    // adding or removing a bay is a structural write through BalanceHangarBays.
    public static class BalanceSquadronView
    {
        private const string HELP = "Bays launch in rotation. Total = squadrons a bay launches over the battle; Max active = its squadrons out at once. "
            + "Ship max active caps all bays: -1 = bay limits only, 0 = launches nothing. Saved battles fit their bays to the new layout on load.";

        public static void Build(VisualElement panel, BalanceRegistration registry, BalanceEditorController controller, Action<Action> structural)
        {
            Label title = new Label("Squadron deployments");
            title.AddToClassList("balance-unit-name");
            panel.Add(title);
            Label help = new Label(HELP);
            help.AddToClassList("balance-muted");
            panel.Add(help);
            ScrollView scroll = new ScrollView { viewDataKey = "balance-squadrons-scroll" };
            scroll.style.flexGrow = 1;
            scroll.style.minHeight = 0;
            panel.Add(scroll);
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, controller.State.Draft);

            var carriers = registry.Units
                .Where(unit => unit.Data is ShipData && unit.Components.OfType<HangarComponent>().Any())
                .GroupBy(unit => (ShipData)unit.Data)
                .OrderBy(group => group.First().Faction).ThenBy(group => group.First().Name);
            foreach (var carrier in carriers)
                ShipCard(scroll, carrier.Key, carrier.ToList(), registry, controller, usage, structural);
            foreach (BalanceUnit station in registry.Units.Where(unit => unit.Data is SpaceStationData).OrderBy(unit => unit.Faction))
                StationCard(scroll, station, registry, controller, usage);
        }

        private static void ShipCard(VisualElement scroll, ShipData data, List<BalanceUnit> users, BalanceRegistration registry,
            BalanceEditorController controller, BalanceDraftUsage usage, Action<Action> structural)
        {
            BalanceUnit first = users[0];
            VisualElement card = Card(scroll, first.Name, string.Join(", ", users.Select(unit => unit.Faction).Distinct()) + " · " + first.Class);
            Dictionary<string, BalanceField> fields = registry.FieldsFor(data).Where(field => field.Group == BalanceFieldGroup.Hangar)
                .ToDictionary(field => field.Stat);
            BalanceDraft draft = controller.State.Draft;
            VisualElement settings = new VisualElement();
            settings.AddToClassList("balance-hangar-settings");
            card.Add(settings);
            foreach (string stat in new[] { "HangarMaxActive", "HangarInitialDelay", "HangarLaunchInterval" })
                settings.Add(Control(fields[stat], controller, usage, false));

            string block = BalanceHangarBays.BlockReason(data, users, registry, draft);
            VisualElement grid = Grid(card);
            int count = data.HangarBays.Count;
            var bays = new List<HangarBay>();
            for (int bay = 0; bay < count; bay++)
            {
                string key = "hangarBays/bay/" + bay + "/";
                VisualElement row = BayRow(grid, (bay + 1).ToString(), fields[key + "squadronType"], fields[key + "reserve"], fields[key + "maxActive"], controller, usage);
                int index = bay;
                Button remove = new Button(() => structural(() => BalanceHangarBays.Remove(data, index))) { text = "Remove", tooltip = block };
                remove.SetEnabled(block.Length == 0 && count > 1);
                row.Add(remove);
                bays.Add(DraftBay(fields[key + "squadronType"], fields[key + "reserve"], fields[key + "maxActive"], draft));
            }

            Button add = new Button(() => structural(() => BalanceHangarBays.Add(data))) { text = "Add bay", tooltip = block };
            add.SetEnabled(block.Length == 0);
            card.Add(add);
            if (block.Length != 0) card.Add(new HelpBox(block, HelpBoxMessageType.Info));
            int cap = int.Parse(fields["HangarMaxActive"].DraftValue(draft), CultureInfo.InvariantCulture);
            Summary(card, new DraftHangar(bays, cap), fields.Values, draft, usage);
        }

        private static void StationCard(VisualElement scroll, BalanceUnit station, BalanceRegistration registry,
            BalanceEditorController controller, BalanceDraftUsage usage)
        {
            VisualElement card = Card(scroll, station.Name, station.Faction + " · one bay per faction, no ship cap");
            int faction = (int)registry.Resolve<FactionCatalog>().GetByKey(station.Faction).FactionType;
            Dictionary<string, BalanceField> fields = registry.FieldsFor(station.Data).Where(field => field.Group == BalanceFieldGroup.Hangar)
                .ToDictionary(field => field.Stat);
            VisualElement settings = new VisualElement();
            settings.AddToClassList("balance-hangar-settings");
            card.Add(settings);
            foreach (string stat in new[] { "HangarInitialDelay", "HangarLaunchInterval" })
                settings.Add(Control(fields[stat], controller, usage, false));
            string key = "hangar/" + faction + "/";
            BayRow(Grid(card), "1", fields[key + "squadronType"], fields[key + "reserve"], fields[key + "maxActive"], controller, usage);
            BalanceDraft draft = controller.State.Draft;
            BalanceField[] own = { fields[key + "squadronType"], fields[key + "reserve"], fields[key + "maxActive"] };
            Summary(card, new DraftHangar(new[] { DraftBay(own[0], own[1], own[2], draft) }, -1), own, draft, usage);
        }

        private static VisualElement Card(VisualElement scroll, string name, string caption)
        {
            VisualElement card = new VisualElement();
            card.AddToClassList("balance-card");
            card.AddToClassList("balance-hangar-card");
            scroll.Add(card);
            Label title = new Label(name);
            title.AddToClassList("balance-title");
            card.Add(title);
            Label subtitle = new Label(caption);
            subtitle.AddToClassList("balance-scope");
            card.Add(subtitle);
            return card;
        }

        private static VisualElement Grid(VisualElement card)
        {
            VisualElement grid = new VisualElement();
            grid.AddToClassList("balance-regen-grid");
            card.Add(grid);
            VisualElement header = Row(grid);
            foreach ((string text, string className) in new[] { ("Bay", "balance-hangar-index"), ("Squadron", "balance-hangar-type"),
                         ("Total", "balance-hangar-number"), ("Max active", "balance-hangar-number") })
            {
                Label label = new Label(text);
                label.AddToClassList("balance-regen-head");
                label.AddToClassList(className);
                header.Add(label);
            }
            return grid;
        }

        private static VisualElement BayRow(VisualElement grid, string index, BalanceField type, BalanceField reserve, BalanceField maxActive,
            BalanceEditorController controller, BalanceDraftUsage usage)
        {
            VisualElement row = Row(grid);
            Label label = new Label(index);
            label.AddToClassList("balance-hangar-index");
            row.Add(label);
            row.Add(Control(type, controller, usage, true, "balance-hangar-type"));
            row.Add(Control(reserve, controller, usage, true, "balance-hangar-number"));
            row.Add(Control(maxActive, controller, usage, true, "balance-hangar-number"));
            return row;
        }

        private static VisualElement Row(VisualElement grid)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("balance-regen-row");
            grid.Add(row);
            return row;
        }

        private static VisualElement Control(BalanceField field, BalanceEditorController controller, BalanceDraftUsage usage, bool cell, string className = "")
        {
            string saved = field.Read();
            string value = field.DraftValue(controller.State.Draft, saved);
            VisualElement control = BalanceFieldView.Control(field, value, usage, next => controller.Edit(field, next));
            control.tooltip = field.Context + " · saved: " + BalanceFieldView.Display(field, saved);
            control.EnableInClassList("balance-changed", value != saved);
            if (cell) control.AddToClassList("balance-editable");
            if (className.Length != 0) control.AddToClassList(className);
            return control;
        }

        private static HangarBay DraftBay(BalanceField type, BalanceField reserve, BalanceField maxActive, BalanceDraft draft) => new HangarBay(
            (SquadronType)int.Parse(type.DraftValue(draft), CultureInfo.InvariantCulture),
            int.Parse(reserve.DraftValue(draft), CultureInfo.InvariantCulture),
            int.Parse(maxActive.DraftValue(draft), CultureInfo.InvariantCulture));

        private static void Summary(VisualElement card, DraftHangar hangar, IEnumerable<BalanceField> fields, BalanceDraft draft, BalanceDraftUsage usage)
        {
            foreach (BalanceField field in fields)
            {
                string error = usage.Validate(field, field.DraftValue(draft));
                if (error.Length != 0) card.Add(new HelpBox(field.Context + " / " + field.Label + ": " + error, HelpBoxMessageType.Error));
            }
            int total = hangar.HangarBays.Sum(bay => bay.Reserve);
            string launched = HangarCapacity.Launches(hangar) ? HangarCapacity.MaxLaunched(hangar).ToString() : "none (cap 0)";
            Label summary = new Label($"Squadrons over the battle: {total} · out at once: {launched}");
            summary.AddToClassList("balance-value");
            card.Add(summary);
        }

        // Draft values in the shape HangarCapacity reads, so the summary follows the game's launch-cap rule.
        private sealed class DraftHangar : IHangarData
        {
            public IReadOnlyList<HangarBay> HangarBays { get; }
            public int HangarMaxActive { get; }
            public float HangarInitialDelay => 0f;
            public float HangarLaunchInterval => 0f;

            public DraftHangar(IReadOnlyList<HangarBay> bays, int maxActive)
            {
                HangarBays = bays;
                HangarMaxActive = maxActive;
            }
        }
    }
}
