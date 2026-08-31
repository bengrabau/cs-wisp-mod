using ColossalFramework.UI;
using UnityEngine;
using WispMod.Simulation;

namespace WispMod.UI
{
    /// <summary>
    /// City-wide WISP dashboard: coverage, capacity and the P&amp;L in one place.
    /// <para>
    /// Built from code rather than derived from a vanilla panel. Every stock
    /// <c>WorldInfoPanel</c> and <c>OverviewPanelBase</c> is a <c>UICustomControl</c> attached
    /// to a prefab in <c>UIView.library</c>, and <c>UIDynamicPanels</c> has no registration
    /// API — its panel table is authored in the scene. Subclassing would inherit the bindings
    /// but none of the layout, so there is nothing to gain by pretending to be one.
    /// </para>
    /// <para>
    /// It exists mainly because our upkeep is charged to the shared Electricity budget line —
    /// <c>ItemClass.Service</c> is a closed enum with no free slot — which makes WISP costs
    /// impossible to separate from power stations in the vanilla budget screen. This is the
    /// only place the business can actually be read.
    /// </para>
    /// </summary>
    public sealed class WispOverviewPanel : UIPanel
    {
        private const float PanelWidth = 400f;
        private const float PanelHeight = 470f;
        private const float Margin = 16f;
        private const float RowHeight = 22f;
        private const float RefreshSeconds = 0.5f;

        private static readonly string[] ZoneNames =
        {
            "Residential", "Commercial", "Industrial", "Office", "IT Cluster"
        };

        private UILabel _subscribers;
        private UILabel _covered;
        private UILabel _unserved;
        private UILabel _orphaned;

        private UILabel _bandwidthLabel;
        private UIProgressBar _bandwidthBar;
        private UILabel _qualityLabel;
        private UIProgressBar _qualityBar;

        private UILabel _income;
        private UILabel _upkeep;
        private UILabel _profit;
        private UILabel _lifetime;

        private readonly UILabel[] _zoneRows = new UILabel[SubscriberRegistry.ZoneCount];

        private float _sinceRefresh;

        public override void Start()
        {
            base.Start();

            backgroundSprite = "MenuPanel2";
            isVisible = false;
            canFocus = true;
            isInteractive = true;
            width = PanelWidth;
            height = PanelHeight;

            relativePosition = new Vector3(120f, 120f);

            BuildChrome();

            float y = 52f;

            y = AddSection("Network", y);
            _subscribers = AddRow("Subscribers", ref y);
            _covered = AddRow("Covered buildings", ref y);
            _unserved = AddRow("Turned away", ref y);
            _orphaned = AddRow("Towers with no backhaul", ref y);

            y += 8f;
            y = AddSection("Capacity", y);
            _bandwidthLabel = AddRow("Bandwidth", ref y);
            _bandwidthBar = AddBar(ref y);
            _qualityLabel = AddRow("Service quality", ref y);
            _qualityBar = AddBar(ref y);

            y += 8f;
            y = AddSection("Weekly finances", y);
            _income = AddRow("Income", ref y);
            _upkeep = AddRow("Upkeep", ref y);
            _profit = AddRow("Profit", ref y);
            _lifetime = AddRow("Earned to date", ref y);

            y += 8f;
            y = AddSection("Subscribers by zone", y);
            for (int i = 0; i < SubscriberRegistry.ZoneCount; i++)
            {
                _zoneRows[i] = AddRow(ZoneNames[i], ref y);
            }

            height = y + Margin;
        }

        private void BuildChrome()
        {
            UILabel title = AddUIComponent<UILabel>();
            title.text = "WISP Network";
            title.textScale = 1.1f;
            title.relativePosition = new Vector3(Margin, 14f);

            // Dragging is not automatic; a panel without a handle is nailed to the screen.
            UIDragHandle handle = AddUIComponent<UIDragHandle>();
            handle.width = PanelWidth - 50f;
            handle.height = 40f;
            handle.relativePosition = Vector3.zero;
            handle.target = this;

            UIButton close = AddUIComponent<UIButton>();
            close.width = 30f;
            close.height = 30f;
            close.normalBgSprite = "buttonclose";
            close.hoveredBgSprite = "buttonclosehover";
            close.pressedBgSprite = "buttonclosepressed";
            close.relativePosition = new Vector3(PanelWidth - 36f, 6f);
            close.eventClick += (component, param) => Hide();
        }

        private float AddSection(string text, float y)
        {
            UILabel label = AddUIComponent<UILabel>();
            label.text = text;
            label.textScale = 0.9f;
            label.textColor = new Color32(150, 200, 255, 255);
            label.relativePosition = new Vector3(Margin, y);

            return y + RowHeight + 2f;
        }

        /// <summary>A caption on the left and a value on the right; returns the value label.</summary>
        private UILabel AddRow(string caption, ref float y)
        {
            UILabel label = AddUIComponent<UILabel>();
            label.text = caption;
            label.textScale = 0.8f;
            label.relativePosition = new Vector3(Margin + 8f, y);

            UILabel value = AddUIComponent<UILabel>();
            value.text = "-";
            value.textScale = 0.8f;
            value.autoSize = false;
            value.width = 170f;
            value.height = RowHeight;
            value.textAlignment = UIHorizontalAlignment.Right;
            value.relativePosition = new Vector3(PanelWidth - 170f - Margin, y);

            y += RowHeight;
            return value;
        }

        private UIProgressBar AddBar(ref float y)
        {
            UIProgressBar bar = AddUIComponent<UIProgressBar>();
            bar.width = PanelWidth - (Margin * 2f) - 8f;
            bar.height = 8f;
            bar.progressSprite = "ProgressBarFill";
            bar.relativePosition = new Vector3(Margin + 8f, y);
            bar.minValue = 0f;
            bar.maxValue = 1f;
            bar.value = 0f;

            y += 16f;
            return bar;
        }

        public override void Update()
        {
            base.Update();

            if (!isVisible)
            {
                return;
            }

            _sinceRefresh += Time.deltaTime;
            if (_sinceRefresh < RefreshSeconds)
            {
                return;
            }

            _sinceRefresh = 0f;
            Refresh();
        }

        private void Refresh()
        {
            if (!WispManager.exists)
            {
                return;
            }

            SubscriberRegistry subs = WispManager.instance.Subscribers;
            BandwidthPool pool = WispManager.instance.Bandwidth;
            WispLedger ledger = WispManager.instance.Ledger;

            _subscribers.text = subs.Subscribers.ToString();
            _covered.text = subs.CoveredBuildings.ToString();
            _unserved.text = subs.UnservedBuildings.ToString();
            _orphaned.text = pool.OrphanedTowers.ToString();

            _bandwidthLabel.text = Units.Bandwidth(pool.Draw) + " of " + Units.Bandwidth(pool.Capacity);
            _bandwidthBar.value = pool.Capacity <= 0
                ? 0f
                : Mathf.Clamp01((float)pool.Draw / pool.Capacity);
            _bandwidthBar.progressColor = pool.Oversubscribed
                ? new Color32(220, 60, 40, 255)
                : new Color32(60, 190, 90, 255);

            int qualityPercent = Mathf.RoundToInt(pool.ServiceQuality * 100f);
            _qualityLabel.text = qualityPercent + "%";
            _qualityBar.value = Mathf.Clamp01(pool.ServiceQuality);
            _qualityBar.progressColor = qualityPercent < 70
                ? new Color32(220, 60, 40, 255)
                : (qualityPercent < 95
                    ? new Color32(220, 180, 40, 255)
                    : new Color32(60, 190, 90, 255));

            _income.text = Units.Money(ledger.WeeklyIncome);
            _upkeep.text = Units.Money(ledger.WeeklyExpenses);

            _profit.text = Units.Money(ledger.WeeklyProfit);
            _profit.textColor = ledger.WeeklyProfit < 0
                ? new Color32(230, 90, 70, 255)
                : new Color32(120, 220, 130, 255);

            _lifetime.text = Units.Money(ledger.LifetimeIncome);

            for (int i = 0; i < SubscriberRegistry.ZoneCount; i++)
            {
                _zoneRows[i].text = subs.ZoneSubscribers(i) + "   " +
                                    Units.Bandwidth(subs.ZoneDemand(i));
            }
        }
    }
}
