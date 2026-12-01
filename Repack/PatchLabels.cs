using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3)
    throw new ArgumentException("Expected original Assembly-CSharp.dll, font helper DLL and output file.");

using var game = ModuleDefinition.ReadModule(args[0]);
using var helper = ModuleDefinition.ReadModule(args[1]);
var label = game.GetType("UILabel");
var mesh = game.GetType("tk2dTextMesh");
var helperMethod = helper.GetType("ChineseLabels").Methods.Single(method => method.Name == "Prepare");
var prepare = game.ImportReference(helperMethod);
prepare.Parameters[0].ParameterType = label;
var currentText = label.Fields.Single(field => field.Name == "mText");
var currentFont = label.Methods.Single(method => method.Name == "get_trueTypeFont");
var activateFont = label.Methods.Single(method => method.Name == "SetActiveFont");
Inject(label.Methods.Single(method => method.Name == "set_text"), prepare, true, true);
Inject(label.Methods.Single(method => method.Name == "OnInit"), prepare, false, false);
var prepareMesh = game.ImportReference(helper.GetType("ChineseLabels").Methods.Single(method => method.Name == "PrepareMesh"));
prepareMesh.Parameters[0].ParameterType = mesh;
Inject(mesh.Methods.Single(method => method.Name == "set_text"), prepareMesh, true, false);
Inject(mesh.Methods.Single(method => method.Name == "Awake"), prepareMesh, false, false);
game.Write(args[2]);

using var rebuilt = ModuleDefinition.ReadModule(args[2]);
foreach (var hook in new[] {
    (Type: "UILabel", Method: "set_text", Target: "Prepare"),
    (Type: "UILabel", Method: "OnInit", Target: "Prepare"),
    (Type: "tk2dTextMesh", Method: "set_text", Target: "PrepareMesh"),
    (Type: "tk2dTextMesh", Method: "Awake", Target: "PrepareMesh"),
})
{
    var method = rebuilt.GetType(hook.Type).Methods.Single(candidate => candidate.Name == hook.Method);
    var calls = method.Body.Instructions.Count(instruction =>
        instruction.OpCode == OpCodes.Call &&
        instruction.Operand is MethodReference target &&
        target.DeclaringType.FullName == "ChineseLabels" && target.Name == hook.Target);
    if (calls != 1)
        throw new InvalidDataException($"Missing or repeated font hook in {hook.Type}.{hook.Method}");
}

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
