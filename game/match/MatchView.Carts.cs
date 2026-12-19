using System.Collections.Generic;
using Godot;
using LaneWars.Render;
using LaneWars.Sim;

namespace LaneWars.Game;

public sealed partial class MatchView
{
    /// <summary>
    /// A cart that walks between a supplier and the building it feeds while the supply link holds
    /// (Farm to Mill, Mill to Bakery). Purely for show: it tells the player the chain is connected.
    /// The cart model is named per race in config/themes.json ("supply_cart").
    /// </summary>
    private sealed class Cart
    {
        public int ToId, FromId;
        public Node3D Node = null!;
        public AnimationPlayer? Player;
        public Vector3 A, B;
        public float Length, T, Wait;
        public int Direction = 1;
    }

    private readonly Dictionary<int, Cart> _carts = new();
    private readonly List<int> _cartsGone = new();
    /// <summary>Number of supply carts on the field (one per working supply link).</summary>
    public int CartCount => _carts.Count;
    private Node3D _cartRoot = null!;
    private const float CartSpeed = 1.5f;   // metres per second
    private const float CartMargin = 2.3f;  // it turns round this far from each building's centre
    private const float CartMinimumRun = 1.5f; // shorter than this between two buildings, it walks beside them
    private const float CartBeside = 0.9f;  // distance from the walls when it walks beside them

    private void ClearCarts()
    {
        foreach (var cart in _carts.Values) cart.Node.QueueFree();
        _carts.Clear();
    }

    private void SyncCarts(Match match)
    {
        foreach (var b in match.Buildings)
        {
            var linked = b.Def.Link != null && b.IsComplete && b.IsLinked && b.SupplierId != 0;
            if (!linked || _carts.TryGetValue(b.Id, out var existing) && existing.FromId == b.SupplierId) continue;
            if (_carts.Remove(b.Id, out var stale)) stale.Node.QueueFree();
            if (!match.Buildings.TryGet(b.SupplierId, out var supplier)) continue;
            var from = W(supplier.X, supplier.Y);
            var to = W(b.X, b.Y);
            var apart = from.DistanceTo(to);
            if (apart < 0.6f) continue;
            var dir = (to - from) / apart;
            Vector3 start, end;
            if (apart - CartMargin * 2f >= CartMinimumRun)
            {
                // Room between the two: from door to door.
                start = from + dir * CartMargin;
                end = to - dir * CartMargin;
            }
            else
            {
                // Wall to wall: the cart goes along the pair instead, on the side towards the camera.
                var side = new Vector3(-dir.Z, 0f, dir.X);
                if (side.Z < -0.01f || Mathf.Abs(side.Z) <= 0.01f && side.X < 0f) side = -side;
                var cell = match.Data.Map.CellSizeMm * 0.001f;
                var out0 = (Mathf.Abs(side.X) * supplier.Def.FootprintW + Mathf.Abs(side.Z) * supplier.Def.FootprintH) * cell * 0.5f;
                var out1 = (Mathf.Abs(side.X) * b.Def.FootprintW + Mathf.Abs(side.Z) * b.Def.FootprintH) * cell * 0.5f;
                var offset = side * (Mathf.Max(out0, out1) + CartBeside);
                start = from + offset;
                end = to + offset;
            }
            var length = start.DistanceTo(end);
            var model = WorldThemeCart(match.Players[b.Player].Race.Id);
            if (model.Length == 0) continue;
            var node = ModelLibrary.Instantiate(ModelKind.Env, model, TeamColors.OfPlayer(b.Player));
            if (node == null)
            {
                WarnOnce($"no model '{model}' in assets/models/env for the supply cart");
                continue;
            }
            var cart = new Cart { ToId = b.Id, FromId = b.SupplierId, Node = node, A = start, B = end, Length = length };
            cart.Player = ModelLibrary.FindAnimationPlayer(node);
            _cartRoot.AddChild(node);
            node.Position = cart.A;
            if (cart.Player != null && cart.Player.HasAnimation("walk"))
            {
                var stride = ModelLibrary.MetaOf(ModelKind.Env, model)?.Animation("walk")?.StrideMetres ?? 0f;
                var seconds = (float)cart.Player.GetAnimation("walk").Length;
                cart.Player.Play("walk");
                if (stride > 0.01f && seconds > 0.01f) cart.Player.SpeedScale = CartSpeed / (stride / seconds);
            }
            _carts[b.Id] = cart;
        }

        _cartsGone.Clear();
        foreach (var cart in _carts.Values)
        {
            var ok = match.Buildings.TryGet(cart.ToId, out var to) && to.IsLinked && to.SupplierId == cart.FromId;
            if (!ok) _cartsGone.Add(cart.ToId);
        }
        foreach (var id in _cartsGone)
            if (_carts.Remove(id, out var cart)) cart.Node.QueueFree();
    }

    private static string WorldThemeCart(string race) => World.RaceTheme.For(race).SupplyCart;

    private void MoveCarts(float gameDt)
    {
        foreach (var cart in _carts.Values)
        {
            var moving = cart.Wait <= 0f && gameDt > 0f;
            if (cart.Player != null)
            {
                if (moving && !cart.Player.IsPlaying()) cart.Player.Play();
                else if (!moving && cart.Player.IsPlaying()) cart.Player.Pause();
            }
            if (cart.Wait > 0f)
            {
                cart.Wait -= gameDt;
                continue;
            }
            cart.T += cart.Direction * CartSpeed * gameDt / cart.Length;
            if (cart.T >= 1f || cart.T <= 0f)
            {
                cart.T = Mathf.Clamp(cart.T, 0f, 1f);
                cart.Direction = -cart.Direction;
                cart.Wait = 1.2f; // loading
            }
            var heading = (cart.B - cart.A) * cart.Direction;
            cart.Node.Position = cart.A.Lerp(cart.B, cart.T);
            cart.Node.Rotation = new Vector3(0f, Mathf.Atan2(heading.X, heading.Z), 0f);
        }
    }
}
