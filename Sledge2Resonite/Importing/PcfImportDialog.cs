using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using Sledge2Resonite.Pcf;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>The panel that asks which effects of a particle file to import (design document, stage 17g).</summary>
internal static class PcfImportDialog
{
    private const float PanelScale = 0.0007f;

    /// <summary>
    /// Shows the panel and waits for the answer. Returns the ticked effects, or null when the user cancels or closes the
    /// panel. Also returns null, with a line in the log, when the panel cannot be made. Call on the world thread.
    /// </summary>
    public static Task<IReadOnlyList<PcfSystem>> AskAsync(string fileName, PcfFile file, IReadOnlyList<PcfSystem> candidates, int limit)
    {
        var answer = new TaskCompletionSource<IReadOnlyList<PcfSystem>>(TaskCreationOptions.RunContinuationsAsynchronously);

        Slot panel = Engine.Current.WorldManager.FocusedWorld.AddSlot("Import: " + fileName);
        panel.PersistentSelf = false;
        panel.OnPrepareDestroy += _ => answer.TrySetResult(null);

        UIBuilder ui = RadiantUI_Panel.SetupPanel(panel, "Import " + fileName, new float2(600f, 800f), false, true);
        RadiantUI_Constants.SetupEditorStyle(ui);
        panel.PositionInFrontOfUser();
        panel.LocalScale *= PanelScale;

        ui.HorizontalHeader(48f, out RectTransform header, out RectTransform rest);
        ui.NestInto(rest);
        ui.HorizontalFooter(48f, out RectTransform footer, out RectTransform list);

        var boxes = new List<Checkbox>(candidates.Count);

        ui.NestInto(header);
        ui.HorizontalLayout(8f, 4f);
        ui.Button("Select all").LocalPressed += (_, _) => boxes.ForEach(box => box.IsChecked = true);
        ui.Button("Select none").LocalPressed += (_, _) => boxes.ForEach(box => box.IsChecked = false);

        ui.NestInto(list);
        ui.ScrollArea();
        ui.VerticalLayout(4f, 4f);
        ui.FitContent(SizeFit.Disabled, SizeFit.PreferredSize);
        ui.Style.MinHeight = 32f;
        for (int i = 0; i < candidates.Count; i++)
        {
            int children = file.ChildrenOf(candidates[i]).Count;
            string label = children == 0 ? candidates[i].Name : $"{candidates[i].Name} (+{children})";
            boxes.Add(ui.Checkbox(label, PcfDialogRules.StartsTicked(i, limit)));
        }

        ui.NestInto(footer);
        ui.HorizontalLayout(8f, 4f);
        ui.Button("Import").LocalPressed += (_, _) =>
        {
            List<PcfSystem> chosen = candidates.Where((_, i) => boxes[i].IsChecked).ToList();
            if (chosen.Count > 0 && answer.TrySetResult(chosen))
            {
                panel.Destroy();
            }
        };
        ui.Button("Cancel").LocalPressed += (_, _) => panel.Destroy();

        return answer.Task;
    }
}
