using System.Collections.Generic;
using System.IO;

namespace BannerlordRadio
{
    internal static class RadioVanillaLibrary
    {
        // Standalone campaign and menu recordings from the installed soundtrack.
        private static readonly (string File, string Name)[] Native =
        {
            ("Maintheme", "Bannerlord|MainTheme"),
            ("MBII_Campaign_Maintheme_Variation", "Bannerlord|MainThemeVariation"),
            ("MBII_Campaign_Track_03", "The Expedition"),
            ("medieval_04_DG2_ARO_the_maiden", "The Maiden"),
            ("world_adventure_07_MKS_ancient_fields", "Ancient Fields"),
            ("fantastic_grounds_02_TSI_dark_soils", "Dark Soils"),
            ("MBII_Warband_Hommage_MASTER_110719", "Warband — Beautiful Land"),
            ("MBII_Warband_Travel_Homage", "Warband — Travel"),
            ("MBII_LOC_Aserai_PH7remix_040618", "Aserai|CampaignTheme"),
            ("Location_Aserai", "Aserai|DramaticTheme"),
            ("MBII_LOC_Batannia_Master_080520", "Battania|CampaignTheme"),
            ("Location_Batannia", "Battania|DramaticTheme"),
            ("MBII_LOC_Empire_epic_291017", "Empire|EpicTheme"),
            ("MBII_LOC_Empire_Folk_Master_080520", "Empire|FolkTheme"),
            ("Location_Empire", "Empire|DramaticTheme"),
            ("MBII_LOC_Kuzait_Master_080520", "Khuzait|CampaignTheme"),
            ("Location_Kuzait", "Khuzait|DramaticTheme"),
            ("MBII_LOC_Sturgia_Master_080520", "Sturgia|CampaignTheme"),
            ("Location_Sturgia", "Sturgia|DramaticTheme"),
            ("MBII_LOC_Vlanda_Master_080520", "Vlandia|CampaignTheme"),
            ("Location_Vlanda", "Vlandia|DramaticTheme")
        };

        private static readonly (string File, string Name)[] WarSails =
        {
            ("MB24_Maintheme", "War Sails|MainTheme"),
            ("EGCAMP - Nord Campaign", "War Sails|NordCampaign"),
            ("EGCAMP - Nordlendingur", "War Sails — Nordlendingur"),
            ("EGCAMP - Nordursjo", "War Sails — Nordursjo"),
            ("EGCAMP - Children of Atha", "War Sails — Children of Atha"),
            ("EGCAMP - Lady of the Pond", "War Sails — Lady of the Pond"),
            ("EGCAMP - Merchant of Tale", "War Sails — Merchant of Tale"),
            ("UOCAMP - Ondas e do Sol", "War Sails — Ondas e do Sol")
        };

        internal static IEnumerable<(string Path, string Name, string Id)> FindTracks(string modulePath, RadioText text)
        {
            string modules = Path.GetDirectoryName(modulePath);
            foreach (var track in FindInModule(modules, "Native", Native, text))
                yield return track;
            foreach (var track in FindInModule(modules, "NavalDLC", WarSails, text))
                yield return track;
        }

        private static IEnumerable<(string Path, string Name, string Id)> FindInModule(
            string modules, string moduleId, (string File, string Name)[] catalog, RadioText text)
        {
            string music = Path.Combine(modules, moduleId, "Music", "PC");
            foreach (var track in catalog)
            {
                string file = track.File + ".ogg";
                string path = Path.Combine(music, file);
                if (File.Exists(path))
                {
                    string[] parts = track.Name.Split('|');
                    string name = parts.Length == 1 ? track.Name : text[parts[0]] + " — " + text[parts[1]];
                    yield return (path, name, moduleId + "/" + file);
                }
            }
        }
    }
}