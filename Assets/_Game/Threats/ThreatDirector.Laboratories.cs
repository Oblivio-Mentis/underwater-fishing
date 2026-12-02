using System.Collections.Generic;
using Raid.Nereid;
using Raid.World;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        const float LabRemoraScale = .87f;
        readonly Dictionary<RoomPlan, double> labRestUntil = new();
        ReefLayout labCoast;
        double nextLabSurvey;

        void RefreshLabAmbushes()
        {
            var coast = ProceduralReef.Active ? ProceduralReef.Active.Layout : null;
            if (depthTier != 1 || coast == null) return;
            if (labCoast != coast)
            {
                labCoast = coast;
                labRestUntil.Clear();
                nextLabSurvey = 0;
            }
            if (DefenseClock < nextLabSurvey) return;
            nextLabSurvey = DefenseClock + .9;
            int active = 0;
            for (int i = attackers.Count - 1; i >= 0; i--)
            {
                var a = attackers[i];
                if (a.labRoom == null) continue;
                if (a.hooks.Count == 0 && a.data.victim < 0 && !DiverNearLab(a.data.position, 62))
                    RemoveOceanPredator(i, false, false);
                else active++;
            }
            var card = defenseTuning.For(DefenseSpecies.Remora);
            if (card == null) return;
            for (int site = 0; site < coast.Dungeons.Count && active < 4; site++)
            {
                var station = coast.Dungeons[site];
                if (station.kind != DungeonKind.FloodedStation || station.rooms.Count == 0 ||
                    !DiverNearLab(station.origin, 43)) continue;
                var room = station.rooms[0];
                if (labRestUntil.TryGetValue(room, out var due) && DefenseClock < due) continue;
                bool occupied = false;
                foreach (var a in attackers)
                    if (a.labRoom == room) { occupied = true; break; }
                if (occupied) continue;
                var random = new ReefRandom(coast.Seed, 63299 + site);
                var rotation = Quaternion.Euler(0, station.yaw + random.Range(-50, 50), 0);
                int socket = random.Next(5);
                var heading = rotation * Vector3.forward;
                if (!FindLabPerch(station, room, ref socket, heading, out var perch)) continue;
                // The next visit can restock the room. Never pop a replacement above a stationary diver.
                if (DiverNearLab(perch, 14)) continue;
                var animal = CreateAttacker(card, perch, heading, LabRemoraScale, -1, 0, 0, card.health, Vector3.zero, true);
                animal.labRoom = room;
                animal.labStation = station;
                animal.labHeading = heading;
                animal.labSocket = socket;
                animal.labPerch = perch;
                animal.labShiftAt = DefenseClock + random.Range(11, 19);
                animal.data.ceilingPerched = true;
                active++;
            }
        }

        static bool DiverNearLab(Vector3 at, float radius)
        {
            foreach (var diver in DiverMotor.ServerDivers)
                if (diver && !diver.IsDead && (diver.transform.position - at).sqrMagnitude <= radius * radius)
                    return true;
            return false;
        }

        static readonly Vector2[] LabSockets =
        {
            new(-.17f,.20f), new(.08f,.24f), new(.16f,-.08f), new(-.12f,-.16f), new(-.23f,.025f)
        };

        // An authored replacement hall can change the ceiling. Test the actual underside.
        static bool FindLabPerch(DungeonPlan station, RoomPlan room, ref int socket, Vector3 heading, out Vector3 perch)
        {
            var rotation = Quaternion.LookRotation(heading);
            for (int i = 0; i < LabSockets.Length; i++)
            {
                int candidate = (socket + i) % LabSockets.Length;
                var local = room.centre + Vector2.Scale(room.size, LabSockets[candidate]);
                var from = station.World(local.x, room.height * .45f, local.y);
                if (!Physics.Raycast(from, Vector3.up, out var hit, room.height * .62f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y > -.6f) continue;
                var point = hit.point + Vector3.down * (.45f * LabRemoraScale);
                if (!MarineSpawn.WithinExpedition(point, LabRemoraScale) ||
                    !SquidScenery.PredatorFits(DefenseSpecies.Remora, point, rotation, LabRemoraScale)) continue;
                socket = candidate;
                perch = point;
                return true;
            }
            perch = default;
            return false;
        }

        bool RetireLabAmbush(DefenseAttacker a)
        {
            if (a.labRoom == null) return false;
            labRestUntil[a.labRoom] = DefenseClock + (DiverNearLab(a.data.position, 62)
                ? Mathf.Max(60, defenseTuning.oceanRespawnSeconds) : 3);
            return true;
        }

        bool InAmbushRoom(DefenseAttacker a, DiverMotor diver)
        {
            if (!EligibleVictim(diver, true) || !diver.CanBeRaidCaptive) return false;
            var at = Quaternion.Inverse(Quaternion.Euler(0, a.labStation.yaw, 0)) *
                (CaptiveChest(diver) - a.labStation.origin);
            var room = a.labRoom;
            return Mathf.Abs(at.x - room.centre.x) < room.size.x * .5f &&
                Mathf.Abs(at.z - room.centre.y) < room.size.y * .5f && at.y > .05f && at.y < room.height;
        }

        bool MoveLabRemora(DefenseAttacker a, Vector3 goal, float speed, float dt)
        {
            var from = a.data.position;
            var step = Vector3.MoveTowards(from, goal, speed * dt) - from;
            if (step.sqrMagnitude < .000001f) return true;
            // Release the suction pad before pitching the long tail toward the roof.
            var aim = Mathf.Max(from.y, from.y + step.y) > a.labPerch.y - 1.15f
                ? a.labHeading : step.normalized;
            var heading = Vector3.RotateTowards(a.data.forward, aim, dt * 5, 0).normalized;
            if (!SetAttackerPosition(a, from + step, heading)) return false;
            a.data.velocity = step / dt;
            return true;
        }

        bool TickLabAmbush(DefenseAttacker a, float dt, ref ThreatSnapshot main)
        {
            if (a.labRoom == null) return false;
            if (a.data.victim >= 0) { TickOceanCapture(a, dt); return true; }
            if (a.data.pose == AttackerPose.Stagger && DefenseClock < a.until) return true;
            if (a.data.pose == AttackerPose.Windup || a.data.pose == AttackerPose.Strike)
            {
                var prey = a.target;
                if (InAmbushRoom(a, prey) && ClearDefenseLine(a.data.position, CaptiveChest(prey), prey))
                {
                    if (a.data.pose == AttackerPose.Windup)
                    {
                        if (DefenseClock < a.until) return true;
                        a.data.ceilingPerched = false;
                        SetPose(a, AttackerPose.Strike, 1.65f);
                    }
                    var chest = CaptiveChest(prey);
                    if (MoveLabRemora(a, chest, defenseTuning.oceanRemoraLungeSpeed, dt))
                    {
                        if ((a.data.position - chest).sqrMagnitude < 1.5f * 1.5f &&
                            SquidScenery.ClearTube(a.data.position, chest, .18f) &&
                            CanSeatRemora(a, prey) && TryCapture(a, prey))
                        {
                            SetPose(a, AttackerPose.Latch, 0);
                            SetFaceLatch(a, prey);
                            MarkPredatorContact(a, chest);
                            return true;
                        }
                        if (DefenseClock < a.until) return true;
                    }
                }
                a.target = null;
                a.labShiftAt = DefenseClock + 9;
                SetPose(a, AttackerPose.Retreat, .75f);
            }

            // Swim below the ceiling when changing sites. Only crawl back against the roof at the socket.
            var delta = a.labPerch - a.data.position;
            if (delta.sqrMagnitude > .018f)
            {
                a.data.ceilingPerched = false;
                var flat = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
                var transit = a.labPerch - Vector3.up * Mathf.Min(.95f, flat * .65f);
                if (!MoveLabRemora(a, transit, a.card.speed * .72f, dt))
                    a.labShiftAt = System.Math.Min(a.labShiftAt, DefenseClock + .8);
                else return true;
            }
            else
            {
                a.data.ceilingPerched = true;
                a.data.forward = a.labHeading;
                a.data.velocity = Vector3.zero;
                a.collider.transform.rotation = Quaternion.LookRotation(a.labHeading);
            }
            if (a.data.pose != AttackerPose.Approach) SetPose(a, AttackerPose.Approach, 0);
            if (DefenseClock < a.nextOceanThink) return true;
            a.nextOceanThink = DefenseClock + .24;
            if (a.data.ceilingPerched)
            {
                float best = 140f;
                foreach (var diver in DiverMotor.ServerDivers)
                {
                    if (!InAmbushRoom(a, diver)) continue;
                    var offset = CaptiveChest(diver) - a.data.position;
                    if (offset.y > -.45f || offset.sqrMagnitude >= best ||
                        !ClearDefenseLine(a.data.position, CaptiveChest(diver), diver)) continue;
                    best = offset.sqrMagnitude;
                    a.target = diver;
                }
                if (a.target)
                {
                    SetPose(a, AttackerPose.Windup, .83f);
                    a.labShiftAt = DefenseClock + 10;
                    return true;
                }
            }
            if (DefenseClock >= a.labShiftAt)
            {
                int socket = (a.labSocket + 1) % LabSockets.Length;
                if (FindLabPerch(a.labStation, a.labRoom, ref socket, a.labHeading, out var next))
                {
                    a.labPerch = next;
                    a.labSocket = socket;
                }
                a.labShiftAt = DefenseClock + 12 + (a.data.id + socket) % 7;
            }
            return true;
        }
    }
}
