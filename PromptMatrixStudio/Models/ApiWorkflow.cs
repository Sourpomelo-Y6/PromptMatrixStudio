using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PromptMatrixStudio.Models
{
    public class WorkflowInput
    {
        public string NodeId { get; }
        public string InputName { get; }
        public string ClassType { get; }
        public string Label { get; }
        public WorkflowInput(string nodeId, string inputName, string classType)
        {
            NodeId = nodeId;
            InputName = inputName;
            ClassType = classType;
            Label = nodeId + " / " + classType + " / " + inputName;
        }
    }

    public class ApiWorkflow
    {
        public List<WorkflowInput> TextInputs { get; } = new List<WorkflowInput>();
        public List<WorkflowInput> IntegerInputs { get; } = new List<WorkflowInput>();
        public List<string> NodeTypes { get; } = new List<string>();

        public static string BuildPrompt(string path, WorkflowInput positive, WorkflowInput negative,
            WorkflowInput seedInput, string positiveText, string negativeText, ulong seed)
        {
            return BuildPromptFromJson(File.ReadAllText(path), positive, negative, seedInput, positiveText, negativeText, seed);
        }

        public static string BuildPromptFromJson(string json, WorkflowInput positive, WorkflowInput negative,
            WorkflowInput seedInput, string positiveText, string negativeText, ulong seed)
        {
            var workflow = ReadJson(json);
            if (positive == null || negative == null || seedInput == null
                || !workflow.TextInputs.Any(i => i.NodeId == positive.NodeId && i.InputName == positive.InputName)
                || !workflow.TextInputs.Any(i => i.NodeId == negative.NodeId && i.InputName == negative.InputName)
                || !workflow.IntegerInputs.Any(i => i.NodeId == seedInput.NodeId && i.InputName == seedInput.InputName)
                || (positive.NodeId == negative.NodeId && positive.InputName == negative.InputName))
                throw new InvalidDataException("ワークフローの入力先を検査してください。");
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("prompt", out var prompt)) root = prompt;
            var graph = root.EnumerateObject().ToDictionary(node => node.Name,
                node => node.Value.EnumerateObject().ToDictionary(property => property.Name, property => (object)property.Value.Clone()));
            foreach (var node in graph.Values)
            {
                var inputs = ((JsonElement)node["inputs"]).EnumerateObject()
                    .ToDictionary(input => input.Name, input => (object)input.Value.Clone());
                // The button requests a single image even if the template uses a larger batch.
                if (inputs.TryGetValue("batch_size", out var batch) && ((JsonElement)batch).ValueKind == JsonValueKind.Number)
                    inputs["batch_size"] = 1;
                node["inputs"] = inputs;
            }
            ((Dictionary<string, object>)graph[positive.NodeId]["inputs"])[positive.InputName] = positiveText;
            ((Dictionary<string, object>)graph[negative.NodeId]["inputs"])[negative.InputName] = negativeText;
            ((Dictionary<string, object>)graph[seedInput.NodeId]["inputs"])[seedInput.InputName] = seed;
            return JsonSerializer.Serialize(graph);
        }

        public static ApiWorkflow Read(string path) => ReadJson(File.ReadAllText(path));

        private static ApiWorkflow ReadJson(string json)
        {
            using var document = JsonDocument.Parse(json);
            var graph = document.RootElement;
            if (graph.ValueKind == JsonValueKind.Object && graph.TryGetProperty("prompt", out var prompt))
                graph = prompt;
            if (graph.ValueKind != JsonValueKind.Object || !graph.EnumerateObject().Any())
                throw new InvalidDataException("API形式のノード一覧が必要です。");
            var result = new ApiWorkflow();
            var nodeIds = new HashSet<string>();
            foreach (var node in graph.EnumerateObject())
            {
                if (!nodeIds.Add(node.Name))
                    throw new InvalidDataException("ノードIDが重複しています：" + node.Name);
                if (node.Value.ValueKind != JsonValueKind.Object
                    || !node.Value.TryGetProperty("class_type", out var type) || type.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(type.GetString())
                    || !node.Value.TryGetProperty("inputs", out var inputs) || inputs.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("API形式で書き出したJSONを選択してください。ノード：" + node.Name);
                result.NodeTypes.Add(type.GetString());
                var names = new HashSet<string>();
                foreach (var input in inputs.EnumerateObject())
                {
                    if (!names.Add(input.Name))
                        throw new InvalidDataException("入力名が重複しています：" + node.Name + "/" + input.Name);
                    var option = new WorkflowInput(node.Name, input.Name, type.GetString());
                    if (input.Value.ValueKind == JsonValueKind.String) result.TextInputs.Add(option);
                    if (input.Value.ValueKind == JsonValueKind.Number && input.Value.TryGetUInt64(out _))
                        result.IntegerInputs.Add(option);
                }
            }
            foreach (var node in graph.EnumerateObject())
            {
                foreach (var input in node.Value.GetProperty("inputs").EnumerateObject())
                {
                    if (input.Value.ValueKind != JsonValueKind.Array) continue;
                    var link = input.Value.EnumerateArray().ToArray();
                    if (link.Length != 2 || link[0].ValueKind != JsonValueKind.String
                        || !nodeIds.Contains(link[0].GetString()) || link[1].ValueKind != JsonValueKind.Number || !link[1].TryGetInt32(out var slot) || slot < 0)
                        throw new InvalidDataException("ノード間の接続が不正です：" + node.Name + "/" + input.Name);
                }
            }
            return result;
        }
    }
}
