using System.Text;

namespace MhSpike;

/// <summary>
/// Extracts the ~125 joint-* marker groups hidden in base.obj (8-vertex cubes
/// placed at joint locations) and maps them onto the Unity Humanoid bone
/// naming/hierarchy — the rig standard our Godot export will follow (Godot's
/// Skeleton3D humanoid profiles use the same bone names). This is the part of
/// the Humanoid alignment that can be done before skinning weights exist:
/// names, parents and positions. Markers with no Humanoid equivalent (lids,
/// tongue, gaze targets, finger/toe tips, palm sub-markers) are listed as
/// auxiliary instead of being silently dropped.
/// </summary>
public static class Joints
{
    public static void ExportMap(MhMesh mesh, string outPath)
    {
        var groups = new SortedDictionary<string, HashSet<int>>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            string g = mesh.QuadGroups[q];
            if (!g.StartsWith("joint-")) continue;
            if (!groups.TryGetValue(g, out var set)) groups[g] = set = new HashSet<int>();
            for (int k = 0; k < 4; k++) set.Add(mesh.QuadIndices[q * 4 + k]);
        }
        var sb = new StringBuilder();
        sb.AppendLine("mh_group,humanoid_bone,parent,centroid_x_dm,centroid_y_dm,centroid_z_dm,note");
        foreach (var (g, verts) in groups)
        {
            double sx = 0, sy = 0, sz = 0;
            foreach (int v in verts) { sx += mesh.Positions[v * 3]; sy += mesh.Positions[v * 3 + 1]; sz += mesh.Positions[v * 3 + 2]; }
            int n = verts.Count;
            var (bone, parent, note) = Map(g);
            sb.AppendLine($"{g},{bone},{parent},{sx / n:F3},{sy / n:F3},{sz / n:F3},\"{note}\"");
        }
        File.WriteAllText(outPath, sb.ToString());
        Console.WriteLine($"joint map: {groups.Count} markers -> {outPath}");
    }

    private static (string Bone, string Parent, string Note) Map(string g)
    {
        string s = g["joint-".Length..];
        string Side(string lr) => lr == "l" ? "Left" : "Right";
        if (s.StartsWith("l-") || s.StartsWith("r-"))
        {
            string side = Side(s[..1]); string rest = s[2..];
            if (rest.StartsWith("finger-"))
            {
                var p = rest["finger-".Length..].Split('-');
                string finger = p[0] switch { "1" => "Thumb", "2" => "Index", "3" => "Middle", "4" => "Ring", "5" => "Little", _ => "?" };
                string seg = p[1] switch { "1" => "Proximal", "2" => "Intermediate", "3" => "Distal", _ => "" };
                if (seg == "") return ("", $"{side}{finger}Distal", "finger tip marker — no Humanoid bone, use as end effector reference");
                string parent = p[1] == "1" ? $"{side}Hand" : $"{side}{finger}" + (p[1] == "2" ? "Proximal" : "Intermediate");
                return ($"{side}{finger}{seg}", parent, "");
            }
            if (rest.StartsWith("toe-"))
                return ("", $"{side}Foot", "toe marker — Humanoid has a single Toes bone per foot (see foot-1); keep as auxiliary");
            return rest switch
            {
                "clavicle" => ($"{side}Shoulder", "UpperChest", ""),
                "shoulder" => ($"{side}UpperArm", $"{side}Shoulder", "MH 'shoulder' marker sits at the humerus head = Humanoid UpperArm origin"),
                "elbow" => ($"{side}LowerArm", $"{side}UpperArm", ""),
                "hand" => ($"{side}Hand", $"{side}LowerArm", ""),
                "hand-2" or "hand-3" => ("", $"{side}Hand", "palm sub-marker — auxiliary"),
                "scapula" => ("", $"{side}Shoulder", "scapula — no Humanoid bone, auxiliary deformation reference"),
                "upper-leg" => ($"{side}UpperLeg", "Hips", ""),
                "knee" => ($"{side}LowerLeg", $"{side}UpperLeg", ""),
                "ankle" => ($"{side}Foot", $"{side}LowerLeg", ""),
                "foot-1" => ($"{side}Toes", $"{side}Foot", "forefoot marker — closest Humanoid equivalent is Toes"),
                "foot-2" => ("", $"{side}Foot", "heel marker — auxiliary"),
                "eye" => ($"{side}Eye", "Head", ""),
                "eye-target" => ("", "Head", "gaze target marker — not a bone, a look-at reference"),
                "upperlid" or "lowerlid" => ("", "Head", "eyelid marker — drive via blendshapes, not a Humanoid bone"),
                _ => ("", "", "unmapped — review manually"),
            };
        }
        return s switch
        {
            "ground" => ("", "", "ground reference marker — not a bone"),
            "pelvis" => ("Hips", "", "root of the Humanoid hierarchy"),
            // Verified against the exported centroids: neck 5.89 > spine-1 4.33 >
            // spine-2 2.80 > spine-3 1.87 > spine-4 1.19 > pelvis 0.73, so MH
            // numbers its spine markers TOP-DOWN. Humanoid wants bottom-up:
            "spine-4" => ("Spine", "Hips", "lowest spine marker (just above pelvis) — verified by centroid height"),
            "spine-3" => ("Chest", "Spine", ""),
            "spine-2" => ("UpperChest", "Chest", ""),
            "spine-1" => ("", "UpperChest", "top spine marker (just below neck) — Humanoid has only Spine/Chest/UpperChest; keep as neck-base auxiliary"),
            "neck" => ("Neck", "UpperChest", ""),
            "head" => ("Head", "Neck", ""),
            "head-2" => ("", "Head", "head-top end marker — auxiliary"),
            "jaw" => ("Jaw", "Head", ""),
            "mouth" => ("", "Head", "mouth marker — sits inside the head at eye height (a control origin, not the lips); blendshape reference, not a bone"),
            _ when s.StartsWith("tongue-") => ("", "Jaw", "tongue marker — no Humanoid bone, auxiliary"),
            _ => ("", "", "unmapped — review manually"),
        };
    }
}
