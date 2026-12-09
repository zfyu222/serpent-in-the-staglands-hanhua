using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3)
    throw new ArgumentException("Expected original Assembly-CSharp.dll, font helper DLL and output file.");

using var game = ModuleDefinition.ReadModule(args[0]);
using var helper = ModuleDefinition.ReadModule(args[1]);
var label = game.GetType("UILabel");
var mesh = game.GetType("tk2dTextMesh");
var prepare = Hook("Prepare", label);
var currentText = label.Fields.Single(field => field.Name == "mText");
var currentFont = label.Methods.Single(method => method.Name == "get_trueTypeFont");
var activateFont = label.Methods.Single(method => method.Name == "SetActiveFont");
Inject(label.Methods.Single(method => method.Name == "set_text"), prepare, true, true);
Inject(label.Methods.Single(method => method.Name == "OnInit"), prepare, false, false);
var prepareMesh = Hook("PrepareMesh", mesh);
Inject(mesh.Methods.Single(method => method.Name == "set_text"), prepareMesh, true, false);
Inject(mesh.Methods.Single(method => method.Name == "Awake"), prepareMesh, false, false);

var processLabel = label.Methods.Single(method => method.Name == "ProcessText" && method.Parameters.Count == 2);
var wrapLabel = processLabel.Body.Instructions.Single(instruction => Calls(instruction, "NGUIText", "WrapText"));
var loadLabelText = processLabel.Body.Instructions.TakeWhile(instruction => instruction != wrapLabel)
    .Last(instruction => instruction.OpCode == OpCodes.Ldfld && instruction.Operand == currentText);
var labelIL = processLabel.Body.GetILProcessor();
var loadDisplayLabel = labelIL.Create(OpCodes.Ldarg_0);
labelIL.InsertAfter(loadLabelText, loadDisplayLabel);
labelIL.InsertAfter(loadDisplayLabel, labelIL.Create(OpCodes.Call, Hook("DisplayBoundLabelText")));

var updateLabel = label.Methods.Single(method => method.Name == "UpdateNGUIText");
var updateText = updateLabel.Body.Instructions.Single(instruction => Calls(instruction, "NGUIText", "Update"));
var updateIL = updateLabel.Body.GetILProcessor();
updateIL.InsertBefore(updateText, updateIL.Create(OpCodes.Call, Hook("SetChineseLabelSpacing")));

var formatMesh = mesh.Methods.Single(method => method.Name == "FormatText" && method.Parameters.Count == 2);
var meshIL = formatMesh.Body.GetILProcessor();
var originalFormat = formatMesh.Body.Instructions[0];
foreach (var instruction in new[] {
    meshIL.Create(OpCodes.Ldarg_0),
    meshIL.Create(OpCodes.Ldarg_2),
    meshIL.Create(OpCodes.Call, Hook("DisplayMeshText", mesh)),
    meshIL.Create(OpCodes.Starg, formatMesh.Parameters[1]),
    meshIL.Create(OpCodes.Ldarg_0),
    meshIL.Create(OpCodes.Ldarg_1),
    meshIL.Create(OpCodes.Ldarg_2),
    meshIL.Create(OpCodes.Call, Hook("TryWrapMesh", mesh)),
    meshIL.Create(OpCodes.Brfalse, originalFormat),
    meshIL.Create(OpCodes.Ret),
})
    meshIL.InsertBefore(originalFormat, instruction);

var meshGeometry = game.GetType("tk2dTextGeomGen");
var geometryFont = meshGeometry.NestedTypes.Single(type => type.Name == "GeomData")
    .Fields.Single(field => field.Name == "fontInst");
var lineSpacingHook = Hook("MeshLineSpacing");
lineSpacingHook.Parameters[1].ParameterType = game.GetType("tk2dFontData");
var spacingMethods = new[] {
    (Type: meshGeometry, Name: "GetMeshDimensionsForString"),
    (Type: meshGeometry, Name: "GetYAnchorForHeight"),
    (Type: meshGeometry, Name: "SetTextMeshGeom"),
    (Type: mesh, Name: "GetEstimatedMeshBoundsForString"),
};
foreach (var entry in spacingMethods)
{
    var method = entry.Type.Methods.Single(candidate => candidate.Name == entry.Name);
    var il = method.Body.GetILProcessor();
    var offsets = method.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldfld &&
        instruction.Operand is FieldReference field && field.Name == "lineSpacing"
        && field.DeclaringType.FullName == "tk2dTextMeshData").ToArray();
    if (offsets.Length == 0)
        throw new InvalidDataException($"No line-height calculation in {entry.Name}");
    foreach (var spacing in offsets)
    {
        var data = entry.Type == mesh ? il.Create(OpCodes.Ldarg_0) : il.Create(OpCodes.Ldarg,
            method.Parameters.Single(parameter => parameter.ParameterType.FullName == geometryFont.DeclaringType.FullName));
        var font = il.Create(OpCodes.Ldfld, entry.Type == mesh
            ? mesh.Fields.Single(field => field.Name == "_fontInst") : geometryFont);
        il.InsertAfter(spacing, data);
        il.InsertAfter(data, font);
        il.InsertAfter(font, il.Create(OpCodes.Call, lineSpacingHook));
    }
}
var equipmentSlotTypes = new[] { "NGUIEquipmentSlot", "NGUIEquipmentSlot2", "NGUIEquipmentSlot3", "NGUIEquipmentSlot4", "NGUIEquipmentSlot5" };
var tooltipBuilders = equipmentSlotTypes.Append("NGUIInventorySlot")
    .Select(type => game.GetType(type).NestedTypes.Single(nested => nested.Name.StartsWith("<OnPress>c__Iterator", StringComparison.Ordinal))
        .Methods.Single(method => method.Name == "MoveNext"))
    .Append(game.GetType("NGUIMerchantSlot").Methods.Single(method => method.Name == "OnSelect"))
    .ToArray();
foreach (var method in tooltipBuilders)
{
    var replace = method.Body.Instructions.Single(instruction =>
        Calls(instruction, "System.Text.RegularExpressions.Regex", "Replace") &&
        instruction.Previous?.Previous?.Operand is string separator && separator == "___");
    var il = method.Body.GetILProcessor();
    il.InsertAfter(replace, il.Create(OpCodes.Call, Hook("DisplayItemDetails")));
}
var inventorySummary = game.GetType("Inv_Text").Methods.Single(method => method.Name == "Update");
var writeSummary = inventorySummary.Body.Instructions.Single(instruction => Calls(instruction, "UILabel", "set_text"));
var summaryIL = inventorySummary.Body.GetILProcessor();
summaryIL.InsertBefore(writeSummary, summaryIL.Create(OpCodes.Call, Hook("DisplayItemDetails")));
game.Write(args[2]);

using var rebuilt = ModuleDefinition.ReadModule(args[2]);
foreach (var hook in new[] {
    (Type: "UILabel", Method: "set_text", Target: "Prepare"),
    (Type: "UILabel", Method: "OnInit", Target: "Prepare"),
    (Type: "tk2dTextMesh", Method: "set_text", Target: "PrepareMesh"),
    (Type: "tk2dTextMesh", Method: "Awake", Target: "PrepareMesh"),
    (Type: "UILabel", Method: "ProcessText", Target: "DisplayBoundLabelText"),
    (Type: "UILabel", Method: "UpdateNGUIText", Target: "SetChineseLabelSpacing"),
    (Type: "tk2dTextMesh", Method: "FormatText", Target: "DisplayMeshText"),
    (Type: "tk2dTextMesh", Method: "FormatText", Target: "TryWrapMesh"),
})
{
    var calls = rebuilt.GetType(hook.Type).Methods.Where(candidate => candidate.Name == hook.Method && candidate.HasBody)
        .SelectMany(candidate => candidate.Body.Instructions)
        .Count(instruction => Calls(instruction, "ChineseLabels", hook.Target));
    if (calls != 1)
        throw new InvalidDataException($"Missing or repeated font hook in {hook.Type}.{hook.Method}");
}
foreach (var entry in spacingMethods)
{
    var method = rebuilt.GetType(entry.Type.FullName).Methods.Single(candidate => candidate.Name == entry.Name);
    if (method.Body.Instructions.Count(instruction => Calls(instruction, "ChineseLabels", "MeshLineSpacing")) !=
        method.Body.Instructions.Count(instruction => instruction.OpCode == OpCodes.Ldfld &&
        instruction.Operand is FieldReference field && field.Name == "lineSpacing" &&
        field.DeclaringType.FullName == "tk2dTextMeshData"))
        throw new InvalidDataException($"Incomplete Chinese line spacing hook in {entry.Name}");
}
foreach (var source in tooltipBuilders.Append(inventorySummary))
{
    var method = rebuilt.GetType(source.DeclaringType.FullName).Methods.Single(candidate => candidate.Name == source.Name);
    if (method.Body.Instructions.Count(instruction => Calls(instruction, "ChineseLabels", "DisplayItemDetails")) != 1)
        throw new InvalidDataException($"Item tooltip hook was not retained in {source.FullName}");
}

MethodReference Hook(string name, TypeDefinition instance = null)
{
    var method = game.ImportReference(helper.GetType("ChineseLabels").Methods.Single(candidate => candidate.Name == name));
    if (instance != null)
        method.Parameters[0].ParameterType = instance;
    return method;
}

static bool Calls(Instruction instruction, string type, string method) =>
    (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt) &&
    instruction.Operand is MethodReference target && target.DeclaringType.FullName == type && target.Name == method;

void Inject(MethodDefinition method, MethodReference hook, bool usesArgument, bool refreshFont)
{
    var il = method.Body.GetILProcessor();
    var start = method.Body.Instructions[0];
    il.InsertBefore(start, il.Create(OpCodes.Ldarg_0));
    if (usesArgument)
        il.InsertBefore(start, il.Create(OpCodes.Ldarg_1));
    else
    {
        il.InsertBefore(start, il.Create(OpCodes.Ldarg_0));
        if (method.DeclaringType == label)
            il.InsertBefore(start, il.Create(OpCodes.Ldfld, currentText));
        else
            il.InsertBefore(start, il.Create(OpCodes.Call, mesh.Methods.Single(candidate => candidate.Name == "get_text")));
    }
    il.InsertBefore(start, il.Create(OpCodes.Call, hook));
    if (refreshFont)
    {
        il.InsertBefore(start, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(start, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(start, il.Create(OpCodes.Call, currentFont));
        il.InsertBefore(start, il.Create(OpCodes.Call, activateFont));
    }
}
