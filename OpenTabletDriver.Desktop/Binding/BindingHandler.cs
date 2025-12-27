using System;
using System.Collections.Generic;
using OpenTabletDriver.Configurations.Parsers.Wacom.Intuos4;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.Output;
using OpenTabletDriver.Desktop.Interop;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;
using OpenTabletDriver.Desktop.Binding.Wheel.Actions;
using OpenTabletDriver.Plugin.Tablet.Wheel.Actions;

#nullable enable

namespace OpenTabletDriver.Desktop.Binding
{
    [PluginIgnore]
    public class BindingHandler : IPositionedPipelineElement<IDeviceReport>
    {
        private readonly TabletReference tablet;
        private readonly uint? wheelSteps;
        private readonly double? halfWheelSteps;
        private readonly double? threeHalfWheelSteps;

        private WheelModeManager wheelManager;
        private uint? lastWheelPosition;
        private float currentWheelDelta;
        private IDeviceReport? lastReport;

        public event Action<IDeviceReport>? Emit;

        public BindingHandler(TabletReference tablet)
        {
            this.tablet = tablet;
            this.wheelSteps = tablet.Properties.Specifications.Wheel?.StepCount ?? 0;
            this.halfWheelSteps = tablet.Properties.Specifications.Wheel?.StepCount / 2d;
            this.threeHalfWheelSteps = this.halfWheelSteps * 3d;

            wheelManager = new WheelModeManager(
                WheelDefaults.LoadFromConfig(tablet),
                new WheelActionFactory()
            );
            
            wheelManager.OnWheelAction = (action, direction) =>
            {
                action.Execute(direction);
            };
            
        }

        public ThresholdBindingState? Tip { set; get; }
        public ThresholdBindingState? Eraser { set; get; }
        private bool _isEraser;

        public Dictionary<int, BindingState?> PenButtons { set; get; } = new();
        public Dictionary<int, BindingState?> AuxButtons { set; get; } = new();
        public Dictionary<int, BindingState?> MouseButtons { set; get; } = new();
        public Dictionary<int, BindingState?> WheelButtons { set; get; } = new();

        public BindingState? MouseScrollDown { set; get; }
        public BindingState? MouseScrollUp { set; get; }

        public DeltaThresholdBindingState? ClockwiseRotation { set; get; }
        public DeltaThresholdBindingState? CounterClockwiseRotation { set; get; }

        public PipelinePosition Position => PipelinePosition.PostTransform;

        public void Consume(IDeviceReport report)
        {
            lastReport = report;

            HandleBinding(report);
            wheelManager.Tick();

            Emit?.Invoke(report);
        }

        public void HandleBinding(IDeviceReport report)
        {
            if (report is IEraserReport eraserReport)
                _isEraser = eraserReport.Eraser;

            if (report is ITabletReport tabletReport)
                HandleTabletReport(tablet, tablet.Properties.Specifications.Pen, tabletReport);

            if (report is IAuxReport auxReport)
                HandleAuxiliaryReport(tablet, auxReport);

            if (report is IMouseReport mouseReport)
                HandleMouseReport(tablet, mouseReport);

            if (report is IWheelButtonReport wheelButtonReport)
                HandleWheelButtonReport(tablet, wheelButtonReport);

            if (report is IAbsoluteWheelReport absoluteWheelReport)
                HandleAbsoluteWheelReport(tablet, absoluteWheelReport);

            if (report is IRelativeWheelReport relativeWheelReport)
                HandleRelativeWheelReport(tablet, relativeWheelReport, relativeWheelReport.Delta);

            if (report is OutOfRangeReport)
                HandleOutOfRangeReport(tablet, report);
        }

        private void HandleOutOfRangeReport(TabletReference tablet, IDeviceReport report)
        {
            foreach (var kv in PenButtons)
                kv.Value?.Invoke(tablet, report, false);
        }

        private void HandleTabletReport(TabletReference tablet, PenSpecifications pen, ITabletReport report)
        {
            float pressurePercent = (float)report.Pressure / pen.MaxPressure * 100f;

            if (_isEraser)
                Eraser?.Invoke(tablet, report, pressurePercent);
            else
                Tip?.Invoke(tablet, report, pressurePercent);

            HandleBindingCollection(tablet, report, PenButtons, report.PenButtons);
        }

        private void HandleAuxiliaryReport(TabletReference tablet, IAuxReport report)
        {
            wheelManager.UpdateAuxButtons(report.AuxButtons);
            HandleBindingCollection(tablet, report, AuxButtons, report.AuxButtons);
        }

        private void HandleMouseReport(TabletReference tablet, IMouseReport report)
        {
            HandleBindingCollection(tablet, report, MouseButtons, report.MouseButtons);

            MouseScrollDown?.Invoke(tablet, report, report.Scroll.Y < 0);
            MouseScrollUp?.Invoke(tablet, report, report.Scroll.Y > 0);
        }

        private void HandleWheelButtonReport(TabletReference tablet, IWheelButtonReport report)
        {
            HandleBindingCollection(tablet, report, WheelButtons, report.WheelButtons);
        }

        private void HandleAbsoluteWheelReport(TabletReference tablet, IAbsoluteWheelReport report)
        {
            int? delta = ComputeWheelDelta(lastWheelPosition, report.Position);
            HandleRelativeWheelReport(tablet, report, delta);
            lastWheelPosition = report.Position;
        }

        private void HandleRelativeWheelReport(TabletReference tablet, IDeviceReport report, int? delta)
        {
            currentWheelDelta += delta ?? 0;

            ClockwiseRotation?.Invoke(tablet, report, ref currentWheelDelta);
            CounterClockwiseRotation?.Invoke(tablet, report, ref currentWheelDelta);

            ClockwiseRotation?.Invoke(tablet, report, false);
            CounterClockwiseRotation?.Invoke(tablet, report, false);
        }

        private int? ComputeWheelDelta(uint? from, uint? to)
        {
            return (int?)((((int?)to - from + threeHalfWheelSteps) % wheelSteps) - halfWheelSteps);
        }

        private static void HandleBindingCollection(
            TabletReference tablet,
            IDeviceReport report,
            IDictionary<int, BindingState?> bindings,
            IList<bool> newStates)
        {
            for (int i = 0; i < newStates.Count; i++)
                if (bindings.TryGetValue(i, out var binding))
                    binding?.Invoke(tablet, report, newStates[i]);
        }

        private void TriggerWheelBinding(string action)
        {
            if (lastReport == null)
                return;
        
            var kb = DesktopInterop.VirtualKeyboard;
        
            switch (action)
            {
                case "ScrollUp":
                    MouseScrollUp?.Invoke(tablet, lastReport, true);
                    break;
        
                case "ScrollDown":
                    MouseScrollDown?.Invoke(tablet, lastReport, true);
                    break;
        
                case "ZoomIn":
                    kb.Press("LeftControl");
                    kb.Press("Plus");
                    kb.Release("Plus");
                    kb.Release("LeftControl");
                    break;
        
                case "ZoomOut":
                    kb.Press("LeftControl");
                    kb.Press("Minus");
                    kb.Release("Minus");
                    kb.Release("LeftControl");
                    break;
        
                case "BrushLarger":
                    kb.Press("RightBracket");
                    kb.Release("RightBracket");
                    break;
        
                case "BrushSmaller":
                    kb.Press("LeftBracket");
                    kb.Release("LeftBracket");
                    break;
        
                case "Undo":
                    kb.Press("LeftControl");
                    kb.Press("Z");
                    kb.Release("Z");
                    kb.Release("LeftControl");
                    break;
        
                case "Redo":
                    kb.Press("LeftControl");
                    kb.Press("LeftShift");
                    kb.Press("Z");
                    kb.Release("Z");
                    kb.Release("LeftShift");
                    kb.Release("LeftControl");
                    break;
        
                case "LayerUp":
                    kb.Press("PageUp");
                    kb.Release("PageUp");
                    break;
        
                case "LayerDown":
                    kb.Press("PageDown");
                    kb.Release("PageDown");
                    break;
            }
        }
    }
}
