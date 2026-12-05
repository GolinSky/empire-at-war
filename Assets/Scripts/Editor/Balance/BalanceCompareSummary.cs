using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EmpireAtWar.Battle.Health;
using UnityEngine.UIElements;

namespace EmpireAtWar.Editor.Balance
{
    public static class BalanceCompareSummary
    {
        private static readonly string[][] DURABILITY = { new[] { "Hull", "MemberHull" }, new[] { "Shields", "MemberShields" } };

        public static void Build(VisualElement panel, List<BalanceUnit> units, BalanceRegistration registry,
            BalanceEditorController controller, bool unitsTab)
        {
            BalanceDraft draft = controller.State.Draft;
            VisualElement grid = new VisualElement { name = "compare-grid" };
            grid.AddToClassList("balance-compare-grid");
            panel.Add(grid);
            BalanceCompareSelection.Bind(grid, controller);

            List<BalanceDpsEstimate> dps;
            List<BalanceDpsEstimate[]> dpsVsClass;
            List<BalanceDpsEstimate> ionVsShields;
            using (BalanceDpsEstimator estimator = new BalanceDpsEstimator(registry))
            {
                dps = units.Select(unit => estimator.Estimate(unit, draft)).ToList();
                dpsVsClass = units.Select(unit => BalanceDpsEstimator.DisplayedClasses
                    .Select(targetClass => estimator.EstimateAgainst(unit, draft, targetClass)).ToArray()).ToList();
                ionVsShields = units.Select(unit => estimator.EstimateIonVsShields(unit, draft)).ToList();
            }
            double ceiling = dps.Where(estimate => estimate.HasValue).Select(estimate => estimate.Value).Append(1).Max();
            BalanceDraftUsage usage = new BalanceDraftUsage(registry, draft);
            float[] maxima = DURABILITY
                .Select(stats => units.Select(unit => Field(unit, registry, stats))
                    .Where(field => field != null)
                    .Select(field => BalanceStatSlider.Maximum(field, draft))
                    .DefaultIfEmpty(100)
                    .Max())
                .ToArray();
            for (int i = 0; i < units.Count; i++)
                Card(grid, units[i], dps[i], dpsVsClass[i], ionVsShields[i], ceiling, maxima, registry, controller, usage, unitsTab);

            BalanceCompareSelection.Update(grid, controller.State);
            Label assumptions = Text(panel, "Draft values · DPS is an AI estimate before accuracy, target modifiers, firing arcs and abilities.", "balance-compare-assumptions");
            assumptions.tooltip = BalanceDpsEstimator.FORMULA + " " + BalanceDpsEstimator.VS_CLASS_FORMULA + " " + BalanceDpsEstimator.ION_SHIELD_FORMULA + " This estimate does not simulate projectile travel, movement, interception or target switching.";
        }

        private static void Card(VisualElement grid, BalanceUnit unit, BalanceDpsEstimate dps, BalanceDpsEstimate[] dpsVsClass,
            BalanceDpsEstimate ionVsShields, double ceiling, float[] maxima,
            BalanceRegistration registry, BalanceEditorController controller, BalanceDraftUsage usage, bool unitsTab)
        {
            BalanceDraft draft = controller.State.Draft;
            Action<BalanceField, string> edit = controller.Edit;
            VisualElement slot = new VisualElement { userData = unit.Id };
            slot.AddToClassList("balance-compare-slot");
            grid.Add(slot);
            VisualElement card = new VisualElement { userData = unit.Id, focusable = true };
            card.AddToClassList("balance-compare-card");
            slot.Add(card);
            card.tooltip = "Click to select; Ctrl+click to toggle; Shift+click to select a range. Ctrl+A selects all; Delete or Backspace (Mac Delete) removes selected units. Drag the background to reorder.";
            BalanceCompareDrag.Bind(card, slot, grid, controller,
                (additive, range) => BalanceCompareSelection.Select(grid, controller, unit.Id, additive, range));
            Heading(card, unit, controller);
            Text(card, unit.Faction + " · " + unit.Class, "balance-compare-caption");

            Section(card, "Durability");
            for (int stat = 0; stat < DURABILITY.Length; stat++)
            {
                BalanceField field = Field(unit, registry, DURABILITY[stat]);
                VisualElement row = new VisualElement();
                row.AddToClassList("balance-compare-health");
                card.Add(row);
                string label = stat == 0 ? "Health" : "Shield";
                Text(row, label + (unit.Kind == BalanceUnitKind.Squadron ? " / member · HP" : " · HP"), "balance-muted");
                if (field == null)
                {
                    Text(row, "N/A", "balance-compare-value");
                    continue;
                }
                row.Add(BalanceStatSlider.Create(field, draft, value => edit(field, value), maxima[stat]));
                if (field.Shared) Text(row, field.DescribeScope(field.Users), "balance-scope");
            }
            bool squadron = unit.Kind == BalanceUnitKind.Squadron;
            BalanceField regenTier = Field(unit, registry, "ShieldRegenTier");
            if (regenTier != null)
            {
                Editable(card, "Shield regen tier", regenTier, draft, usage, edit);
                Editable(card, "Shield regen multiplier", Field(unit, registry, "ShieldRegenMultiplier"), draft, usage, edit);
                Editable(card, "Faction tier regen (HP)", Field(unit, registry, BalanceUnitAdapter.SHIELD_REGEN_TIER_VALUE + regenTier.DraftValue(draft)), draft, usage, edit);
            }
            else if (squadron) Editable(card, "Shield regen (share of max / s)", Field(unit, registry, "ShieldRegenFractionPerSecond"), draft, usage, edit);
            else Editable(card, "Shield regen (HP)", Field(unit, registry, "ShieldRegenerateValue"), draft, usage, edit);
            Editable(card, "Shield regen delay (s)", Field(unit, registry, "ShieldRegenerateDelay"), draft, usage, edit);
            if (squadron) Metric(card, "Shield regen / member", SquadronShieldRegenPercent(unit, registry, draft), "% of max/s");
            else Metric(card, "Shield regen", ShieldRegenRate(unit, registry, draft), "HP/s");

            Section(card, "Mobility & economy");
            Editable(card, "Speed (u/s)", Field(unit, registry, "Speed", "CruiseSpeed"), draft, usage, edit);
            Editable(card, "Height level", Field(unit, registry, "HeightTier", "Height"), draft, usage, edit);
            Editable(card, "Cost (credits)", Field(unit, registry, "Price"), draft, usage, edit);
            Editable(card, "Population cap", Field(unit, registry, "UnitCapacity"), draft, usage, edit);
            Editable(card, "Build time (s)", Field(unit, registry, "BuildTime"), draft, usage, edit);
            Editable(card, "Available level", Field(unit, registry, "AvailableLevel"), draft, usage, edit);

            Section(card, "Firepower");
            Editable(card, "Radar range", Field(unit, registry, "Range"), draft, usage, edit);
            Metric(card, "Base DPS", dps.ToString(), "dmg/s");
            if (dps.HasValue)
            {
                ProgressBar bar = new ProgressBar { lowValue = 0, highValue = (float)ceiling, value = (float)dps.Value, title = "" };
                bar.AddToClassList("balance-dps-meter");
                card.Add(bar);
            }
            for (int i = 0; i < dpsVsClass.Length; i++)
                Metric(card, "DPS vs " + BalanceDpsEstimator.DisplayedClasses[i], dpsVsClass[i].ToString(), "dmg/s");
            Metric(card, "Ion vs shields", ionVsShields.ToString(), "dmg/s");

            int count = unit.Mounts.Distinct().Count();
            Button hardpoints = new Button { text = "View hardpoints (" + count + ")", name = "compare-view-hardpoints" };
            hardpoints.clicked += () => UnityEditor.PopupWindow.Show(hardpoints.worldBound, new BalanceHardpointsPopup(unit, registry, controller));
            hardpoints.SetEnabled(count > 0);
            card.Add(hardpoints);
            if (!unitsTab) return;
            Button details = new Button(() => controller.OpenUnit(unit.Id)) { text = "Edit unit", name = "units-edit-unit" };
            details.AddToClassList("balance-unit-edit");
            card.Add(details);
        }

        private static void Heading(VisualElement card, BalanceUnit unit, BalanceEditorController controller)
        {
            VisualElement heading = new VisualElement();
            heading.AddToClassList("balance-compare-card-heading");
            card.Add(heading);
            heading.Add(new Label("↕") { name = "compare-drag-handle", tooltip = "Drag to reorder; Escape cancels", focusable = true });
            if (unit.Icon != null)
            {
                Image icon = new Image { name = "unit-icon", sprite = unit.Icon, scaleMode = UnityEngine.ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                icon.AddToClassList("balance-unit-icon");
                heading.Add(icon);
            }

            Text(heading, unit.Name, "balance-compare-unit-name");
            Button remove = new Button(() => controller.RemovePin(unit.Id)) { text = "×", name = "compare-remove-unit", tooltip = "Remove " + unit.Name };
            remove.AddToClassList("balance-compare-remove");
            heading.Add(remove);
        }

        public static void BuildHardpoints(VisualElement panel, BalanceUnit unit, BalanceRegistration registry, BalanceDraft draft,
            BalanceDraftUsage usage, Action<BalanceField, string> edit)
        {
            Dictionary<HardPoint, float> health = null;
            if (unit.Kind == BalanceUnitKind.Ship)
            {
                BalanceField hullField = registry.Fields[unit.Fields["Hull"]];
                IEnumerable<BalanceField> inputs = unit.Mounts.Distinct().SelectMany(registry.FieldsFor)
                    .Where(field => !field.SharedMountSource && (field.Stat == "healthWeight" || field.Stat == "unlockLevel"))
                    .Append(hullField);
                string[] issues = inputs.Select(field => (field, error: field.Validate(field.DraftValue(draft))))
                    .Where(entry => entry.error.Length > 0).Select(entry => entry.field.Context + ": " + entry.error).ToArray();
                if (issues.Length > 0)
                    panel.Add(new HelpBox("Computed hardpoint health unavailable until draft values are valid.\n" + string.Join("\n", issues), HelpBoxMessageType.Error));
                else if (float.Parse(hullField.DraftValue(draft), CultureInfo.InvariantCulture) <= 0f)
                    panel.Add(new HelpBox("Computed hardpoint health requires hull greater than zero.", HelpBoxMessageType.Error));
                else health = BalanceUnitAdapter.HardPointHealth(unit, registry, draft);
            }
            if (health != null && health.Count > 0)
            {
                float hull = float.Parse(registry.Fields[unit.Fields["Hull"]].DraftValue(draft), CultureInfo.InvariantCulture);
                float total = health.Values.Sum();
                Metric(panel, "Total hardpoint HP", total.ToString(CultureInfo.InvariantCulture), "HP");
                Metric(panel, "Hardpoint HP / hull", (total / hull).ToString(CultureInfo.InvariantCulture), "×");
                if (total < hull) panel.Add(new HelpBox("Total hardpoint HP is below hull; every subsystem can be lost before the ship dies.", HelpBoxMessageType.Warning));
            }
            foreach (UnityEngine.Object mount in unit.Mounts.Distinct())
            {
                VisualElement hardpoint = new VisualElement();
                hardpoint.AddToClassList("balance-compare-hardpoint");
                panel.Add(hardpoint);
                Text(hardpoint, mount.name, "balance-compare-hardpoint-name");
                if (mount is HardPoint point && health != null && health.TryGetValue(point, out float hitPoints))
                {
                    Metric(hardpoint, "Computed health (level 1)", hitPoints.ToString(CultureInfo.InvariantCulture), "HP");
                }
                if (unit.Kind == BalanceUnitKind.Ship)
                {
                    Editable(hardpoint, "Health weight", registry.FieldsFor(mount).Single(field => field.Stat == "healthWeight" && !field.SharedMountSource), draft, usage, edit);
                }
                BalanceField weapon = registry.FieldsFor(mount).FirstOrDefault(field => !field.SharedMountSource && field.Stat == "WeaponType");
                if (weapon != null) Editable(hardpoint, "Weapon type", weapon, draft, usage, edit);
                else Text(hardpoint, ((HardPoint)mount).HardPointType.ToString(), "balance-muted");
            }
        }

        private static BalanceField Field(BalanceUnit unit, BalanceRegistration registry, params string[] stats)
        {
            foreach (string stat in stats)
            {
                if (unit.Fields.TryGetValue(stat, out string key)) return registry.Fields[key];
            }
            return null;
        }

        private static void Editable(VisualElement panel, string title, BalanceField field, BalanceDraft draft,
            BalanceDraftUsage usage, Action<BalanceField, string> edit)
        {
            if (field == null)
            {
                Metric(panel, title, "N/A", "");
                return;
            }

            VisualElement container = new VisualElement { userData = field.Key };
            container.AddToClassList("balance-compare-edit");
            panel.Add(container);
            VisualElement row = new VisualElement();
            row.AddToClassList("balance-compare-stat");
            container.Add(row);
            Text(row, title, "balance-compare-label");
            string saved = field.Read();
            string value = field.DraftValue(draft, saved);
            VisualElement control = BalanceFieldView.Control(field, value, usage, next => edit(field, next));
            control.AddToClassList("balance-compare-input");
            control.tooltip = field.Context + " · saved: " + BalanceFieldView.Display(field, saved);
            row.Add(control);
            bool sourceStaged = field.InheritsSource && draft.Changes.Any(change => change.Key == field.SourceKey);
            control.SetEnabled(!sourceStaged);
            if (sourceStaged) Text(container, "Linked to staged shared source", "balance-scope");
            if (field.Shared) Text(container, field.DescribeScope(usage.Users(field)), "balance-scope");
            row.EnableInClassList("balance-changed", value != saved);
            string error = usage.Validate(field, value);
            if (error.Length != 0) container.Add(new HelpBox(error, HelpBoxMessageType.Error));
        }

        // Runtime restores the regen amount once per regen delay, so the rate is amount / delay.
        private static string ShieldRegenRate(BalanceUnit unit, BalanceRegistration registry, BalanceDraft draft)
        {
            BalanceField delayField = Field(unit, registry, "ShieldRegenerateDelay");
            double? delay = delayField == null ? null : Number(delayField.DraftValue(draft));
            double? amount = ShieldRegenAmount(unit, registry, draft);
            return delay > 0 && amount.HasValue ? (amount.Value / delay.Value).ToString(CultureInfo.InvariantCulture) : "N/A";
        }

        // Squadrons restore a share of each fighter's own max shields per second, whatever the regen delay.
        private static string SquadronShieldRegenPercent(BalanceUnit unit, BalanceRegistration registry, BalanceDraft draft)
        {
            BalanceField field = Field(unit, registry, "ShieldRegenFractionPerSecond");
            double? fraction = field == null ? null : Number(field.DraftValue(draft));
            return fraction.HasValue ? (fraction.Value * 100d).ToString(CultureInfo.InvariantCulture) : "N/A";
        }

        private static double? ShieldRegenAmount(BalanceUnit unit, BalanceRegistration registry, BalanceDraft draft)
        {
            BalanceField tier = Field(unit, registry, "ShieldRegenTier");
            if (tier == null)
            {
                BalanceField value = Field(unit, registry, "ShieldRegenerateValue");
                return value == null ? null : Number(value.DraftValue(draft));
            }
            BalanceField tierValue = Field(unit, registry, BalanceUnitAdapter.SHIELD_REGEN_TIER_VALUE + tier.DraftValue(draft));
            BalanceField multiplier = Field(unit, registry, "ShieldRegenMultiplier");
            return Number(multiplier.DraftValue(draft)) * Number(tierValue.DraftValue(draft));
        }

        private static double? Number(string value) =>
            double.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number) ? number : null;

        private static void Metric(VisualElement panel, string title, string value, string unit)
        {
            VisualElement row = new VisualElement { userData = title };
            row.AddToClassList("balance-compare-stat");
            panel.Add(row);
            Text(row, title, "balance-compare-label");
            string text = Number(value) is double number
                ? number.ToString("N2", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.') + " " + unit
                : value;
            Text(row, text, "balance-compare-value");
        }

        private static void Section(VisualElement panel, string title) => Text(panel, title, "balance-compare-section");

        private static Label Text(VisualElement panel, string text, string className)
        {
            Label label = new Label(text);
            label.AddToClassList(className);
            panel.Add(label);
            return label;
        }
    }
}
