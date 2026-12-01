using System.Linq;
using System.Numerics;
using Content.Server._BlackM.Elevator;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Elevator;
using Content.Shared._BlackM.WalkBob;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Robust.Shared;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._BlackM.Elevator;

[TestFixture]
public sealed class ArrivalDriveCheckpointTest
{
    [Test]
    public async Task GuardsInspectTheCarBeforeThePassengerReachesTheElevator()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid rider = default;
        EntityUid station = default;
        EntityUid car = default;
        EntityUid road = default;
        EntityUid lead = default;
        EntityUid armed = default;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.NetTickrate, 30);
            station = entities.SpawnEntity("StandardNanotrasenStation", map.GridCoords);
            var config = entities.EnsureComponent<BlackMElevatorStationComponent>(station);
            config.ElevatorMap = new("/Maps/_BlackM/Elevator/elevator.yml");
            config.ArrivalDriveDuration = 20.23f;
            config.ArrivalDriveGManChance = 0;

            var spawned = server.System<StationSpawningSystem>().SpawnPlayerCharacterOnStation(station, "Passenger", null);
            Assert.That(spawned, Is.Not.Null);
            rider = spawned!.Value;

            if (server.System<InventorySystem>().TryGetSlotEntity(rider, "passport", out var passport))
                entities.DeleteEntity(passport);

            car = entities.GetComponent<TransformComponent>(rider).ParentUid;
            var state = entities.GetComponent<BlackMArrivalDriveStateComponent>(car);
            Assert.That(state.Guards, Has.Count.EqualTo(2));
            Assert.That(state.Guards[0].Flashlight, Is.True);
            road = state.Road!.Value;
            lead = state.Guards[0].Uid;
            armed = state.Guards[1].Uid;
        });

        await server.WaitRunTicks(pair.SecondsToTicks(24));
        var inspected = false;
        var leadWalked = false;
        var armedWalked = false;
        for (var second = 0; second < 35 && !inspected; second++)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(1));
            await server.WaitAssertion(() =>
            {
                leadWalked |= entities.GetComponent<WalkBobComponent>(lead).VisualSpeedOverride is > 0f;
                var armedBob = entities.GetComponent<WalkBobComponent>(armed);
                armedWalked |= armedBob.VisualSpeedOverride is > 0f;

                if (!entities.TryGetComponent<DoAfterComponent>(armed, out var actions))
                    return;

                inspected = actions.DoAfters.Values.Any(action => !action.Cancelled && !action.Completed
                    && action.Args.Event is BlackMArrivalDriveGuardInspectDoAfterEvent);
                if (inspected)
                {
                    Assert.That(armedBob.VisualSpeedOverride, Is.EqualTo(0f));
                    var carTransform = entities.GetComponent<TransformComponent>(car);
                    var guardTransform = entities.GetComponent<TransformComponent>(armed);
                    var relative = Vector2.Transform(guardTransform.LocalPosition, carTransform.InvLocalMatrix);
                    Assert.That(relative.Y, Is.InRange(1.15f, 1.4f), "The guard should stand just behind the rear bumper.");
                    Assert.That(relative.X, Is.InRange(-0.3f, 0.3f), "The guard should stand near the center of the trunk.");
                    Assert.That(entities.HasComponent<BlackMArrivalDriveRiderComponent>(rider), Is.True);
                }
            });
        }
        Assert.That(inspected, Is.True);
        Assert.That(leadWalked, Is.True);
        Assert.That(armedWalked, Is.True);

        var arrived = false;
        for (var second = 0; second < 90 && !arrived; second++)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(1));
            await server.WaitAssertion(() => arrived = !entities.EntityExists(road));
        }
        Assert.That(arrived, Is.True);

        await server.WaitAssertion(() =>
        {
            var config = entities.GetComponent<BlackMElevatorStationComponent>(station);
            Assert.That(config.ArrivalDriveSlots, Is.Empty);
            Assert.That(entities.HasComponent<BlackMArrivalDriveRiderComponent>(rider), Is.False);
            Assert.That(entities.GetComponent<TransformComponent>(rider).MapID, Is.EqualTo(config.ElevatorMapId));
        });
        await pair.CleanReturnAsync();
    }
}
