#region
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Brigid.Models;

/// <summary>
///     An entry of an NPC's item list dragged by its name, from the Vault window of the new HUD (BRIG-198). A drop on the
///     Inventory window withdraws it; at the root the drag ends with no action.
/// </summary>
public sealed record StockDragPayload(string Name, Texture2D? Icon) : IDragIconPayload;
