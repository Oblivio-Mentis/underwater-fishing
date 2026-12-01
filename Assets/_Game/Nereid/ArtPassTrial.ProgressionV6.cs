#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;

namespace Raid.Nereid
{
    internal sealed partial class ArtPassTrial
    {
        IEnumerator CaptureProgressionV6(DiverMotor owner, RaidWorld world, Camera eye, ShipConsole station)
        {
            var app = UiRoot.Instance;
            var tree = app.skills;
            world.Team.Treasury = new MaterialCost(10000000,10000000,10000000,10000000);
            world.Team.gamePhase = GameCyclePhase.Night;
            world.Team.nightRemaining = 240;
            yield return Await("V6 ready for purchase", () => world.View.CanBuyUpgrades && world.LocalProgress != null, 8);

            IEnumerator Click(Transform target)
            {
                var button = target.GetComponent<UnityEngine.UI.Button>();
                owner.LookAtConsole(button ? UiQaProbe.ReticleTarget(button) : target.position);
                yield return new WaitForSecondsRealtime(.38f);
                if (!app.QaClickReticle()) throw new InvalidOperationException("V6 click missed " + target.name + " " + app.ReticleControl);
                yield return new WaitForSecondsRealtime(.34f);
            }

            IEnumerator Photograph(string key)
            {
                owner.LookAtConsole(station.screenAnchor.position);
                yield return new WaitForSecondsRealtime(.38f);
                UiQaProbe.CaptureArtView(Path.Combine(folder, key + ".png"));
            }

            UiSkillNodeView FindCard(string key) => tree.graph.GetComponentsInChildren<UiSkillNodeView>()
                .Single(card => card.name == key);

            IEnumerator Buy(string key)
            {
                var card = FindCard(key);
                var offer = SkillTreeDefinition.Get(card.skill);
                int revision = world.Team.teamRevision;
                var balance = world.Team.Treasury;
                owner.LookAtConsole(card.transform.position);
                yield return new WaitForSecondsRealtime(.29f);
                if (!app.QaBuyReticle()) throw new InvalidOperationException("V6 hold missed " + key + " " + app.ReticleControl);
                string recording = Path.Combine(folder, "buy-" + key);
                Directory.CreateDirectory(recording);
                float start = Time.unscaledTime;
                int index = 0;
                while (Time.unscaledTime - start < 1.55f)
                {
                    if (!Application.isBatchMode)
                    {
                        yield return new WaitForEndOfFrame();
                        var frame = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(recording, $"{index++:000}.jpg"), frame.EncodeToJPG(88));
                        Destroy(frame);
                    }
                    yield return new WaitForSecondsRealtime(.055f);
                }
                if (!world.Team.Treasury.Equals(balance.Subtract(offer.Cost)) || world.Team.teamRevision != revision + 1)
                    throw new InvalidOperationException($"V6 purchase {key} did not debit exactly once.");
                Debug.Log($"[Progression V6] {key} purchased through physical monitor, rank {offer.Rank}, one debit.");
            }

            yield return Photograph("00-progression");
            yield return Click(tree.categories[0].button.transform);
            yield return Photograph("01-personal");
            for (int i = 0; i < 3; i++)
            {
                yield return Click(tree.categories[i].button.transform);
                if (i == 0) yield return Buy("harpoon.reel1");
                yield return Photograph("branch-" + SkillTreeDefinition.Branches[i].Index);
                yield return Click(tree.centerGraph.transform);
                yield return Photograph("overview-" + i);
                yield return Click(tree.backButton.transform);
            }
            yield return Click(tree.hubBack.transform);
            yield return Click(tree.categories[1].button.transform);
            yield return Photograph("02-team");
            for (int i = 0; i < 5; i++)
            {
                yield return Click(tree.categories[i].button.transform);
                yield return Photograph("branch-" + (i + 3));
                yield return Click(tree.centerGraph.transform);
                yield return Photograph("overview-" + (i + 3));
                yield return Click(tree.backButton.transform);
            }
            yield return Click(tree.categories[5].button.transform);
            yield return Photograph("03-technology-categories");
            for (int category = 0; category < 4; category++)
            {
                yield return Click(tree.categories[category].button.transform);
                int items = TechCatalog.Items.Count(item => item.category == category);
                for (int i = 0; i < items; i++)
                {
                    var item = TechCatalog.Items.Where(candidate => candidate.category == category).ElementAt(i);
                    yield return Click(tree.categories[i].button.transform);
                    if (tree.graph.GetComponentsInChildren<UiSkillNodeView>().Count(node => node.technology != null) != 1)
                        throw new InvalidOperationException("Locked technology must contain exactly one purchase oval.");
                    yield return Photograph("tech-" + item.id);
                    if (item.id == "charge")
                    {
                        yield return Buy("dynamite");
                        if (world.View.TechRank("charge","unlock") != 1 || !FindCard("dynamite").frame.ellipse)
                            throw new InvalidOperationException("The purchased technology oval did not update.");
                        yield return Photograph("tech-charge-unlocked");
                    }
                    yield return Click(tree.backButton.transform);
                }
                if (category + 1 < 4) yield return Click(tree.hubBack.transform);
            }
        }
    }
}
#endif
