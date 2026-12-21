using System.IO;
using System.Linq;
using KraImporter.Core;
using UnityEngine;

namespace StillAwake.EditorTools
{
    // Export just the window. Flattened previews also contain the old chair and table.
    public static class WindowLayers
    {
        public static void Export()
        {
            ExportLayer("overview_half", "layer27");
            System.GC.Collect();
            ExportLayer("overview_closed", "layer26");
        }

        static void ExportLayer(string name, string layer)
        {
            string source = Path.GetFullPath("Assets/Art/Sources/Rooms/Updates~/" + name + ".kra");
            var drawing = new KraParser().ParseKraFile(source);
            var pixels = drawing.Layers.Single(l => l.FileName == layer).LayerPixels;
            var texture = KraTextureUtils.CreateTextureFromLayerPixels(drawing.Width, drawing.Height, pixels);
            File.WriteAllBytes("Assets/Art/Resources/Rooms/" + name + ".png", texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(drawing.MergedImage);
        }
    }
}
