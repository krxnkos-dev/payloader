using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NJsonSchema;
using Payloader.Models;
using System.Collections.ObjectModel;

namespace Payloader.Services
{
    public static class SchemaParser
    {
        /// <summary>
        /// Parse a JSON Schema string into PayloadFields.
        /// </summary>
        public static ObservableCollection<PayloadField> ParseJsonSchema(string schemaJson)
        {
            var fields = new ObservableCollection<PayloadField>();

            try
            {
                var schema = JsonSchema.FromJsonAsync(schemaJson).GetAwaiter().GetResult();
                ParseSchemaProperties(schema, fields, 0, string.Empty, new HashSet<string>());
            }
            catch
            {
                // If NJsonSchema parsing fails, try treating it as a plain JSON object
                var jObj = JObject.Parse(schemaJson);

                // Check if it looks like a JSON schema (has "properties" key)
                if (jObj.ContainsKey("properties"))
                {
                    var props = jObj["properties"] as JObject;
                    var required = jObj["required"]?.ToObject<List<string>>() ?? new List<string>();
                    if (props != null)
                    {
                        foreach (var prop in props.Properties())
                        {
                            var field = ParseSchemaProperty(prop.Name, prop.Value as JObject, 0, string.Empty, required);
                            if (field != null)
                                fields.Add(field);
                        }
                    }
                }
                else
                {
                    // Not a schema, treat as sample payload
                    return ParseSamplePayload(schemaJson);
                }
            }

            return fields;
        }

        private static void ParseSchemaProperties(JsonSchema schema, ObservableCollection<PayloadField> fields,
            int depth, string parentPath, HashSet<string> visited)
        {
            if (schema.ActualProperties == null) return;

            var requiredProps = schema.RequiredProperties ?? new HashSet<string>();

            foreach (var prop in schema.ActualProperties)
            {
                var key = string.IsNullOrEmpty(parentPath) ? prop.Key : $"{parentPath}.{prop.Key}";
                if (visited.Contains(key)) continue;
                visited.Add(key);

                var propSchema = prop.Value;
                var field = new PayloadField
                {
                    Name = prop.Key,
                    FieldType = MapSchemaType(propSchema),
                    IsRequired = requiredProps.Contains(prop.Key),
                    Description = propSchema.Description ?? string.Empty,
                    Depth = depth,
                    ParentPath = parentPath,
                    Placeholder = GetPlaceholder(propSchema),
                    Value = GetDefaultValue(propSchema)
                };

                if (propSchema.Type == JsonObjectType.Object && propSchema.ActualProperties?.Count > 0)
                {
                    ParseSchemaProperties(propSchema, field.Children, depth + 1, key, visited);
                }
                else if (propSchema.Type == JsonObjectType.Array && propSchema.Item != null)
                {
                    if (propSchema.Item.Type == JsonObjectType.Object)
                    {
                        ParseSchemaProperties(propSchema.Item, field.Children, depth + 1, key, visited);
                    }
                }

                fields.Add(field);
            }
        }

        private static PayloadField? ParseSchemaProperty(string name, JObject? propDef, int depth,
            string parentPath, List<string> required)
        {
            if (propDef == null) return null;

            var typeStr = propDef["type"]?.ToString() ?? "string";
            var field = new PayloadField
            {
                Name = name,
                FieldType = MapTypeString(typeStr, propDef["format"]?.ToString()),
                IsRequired = required.Contains(name),
                Description = propDef["description"]?.ToString() ?? string.Empty,
                Depth = depth,
                ParentPath = parentPath,
                Value = propDef["default"]?.ToString() ?? propDef["example"]?.ToString() ?? string.Empty
            };

            var fullPath = string.IsNullOrEmpty(parentPath) ? name : $"{parentPath}.{name}";

            if (typeStr == "object" && propDef["properties"] is JObject nestedProps)
            {
                var nestedRequired = propDef["required"]?.ToObject<List<string>>() ?? new List<string>();
                foreach (var nested in nestedProps.Properties())
                {
                    var child = ParseSchemaProperty(nested.Name, nested.Value as JObject, depth + 1, fullPath, nestedRequired);
                    if (child != null)
                        field.Children.Add(child);
                }
            }
            else if (typeStr == "array" && propDef["items"] is JObject itemDef)
            {
                if (itemDef["type"]?.ToString() == "object" && itemDef["properties"] is JObject arrayItemProps)
                {
                    var itemRequired = itemDef["required"]?.ToObject<List<string>>() ?? new List<string>();
                    foreach (var nested in arrayItemProps.Properties())
                    {
                        var child = ParseSchemaProperty(nested.Name, nested.Value as JObject, depth + 1, fullPath, itemRequired);
                        if (child != null)
                            field.Children.Add(child);
                    }
                }
            }

            return field;
        }

        /// <summary>
        /// Parse a sample JSON payload into PayloadFields, inferring types from values.
        /// </summary>
        public static ObservableCollection<PayloadField> ParseSamplePayload(string json)
        {
            var fields = new ObservableCollection<PayloadField>();
            var jToken = JToken.Parse(json);

            if (jToken is JObject jObj)
            {
                ParseJObject(jObj, fields, 0, string.Empty);
            }
            else if (jToken is JArray jArr && jArr.Count > 0 && jArr[0] is JObject firstObj)
            {
                ParseJObject(firstObj, fields, 0, string.Empty);
            }

            return fields;
        }

        private static void ParseJObject(JObject obj, ObservableCollection<PayloadField> fields,
            int depth, string parentPath)
        {
            foreach (var prop in obj.Properties())
            {
                var fullPath = string.IsNullOrEmpty(parentPath) ? prop.Name : $"{parentPath}.{prop.Name}";

                var field = new PayloadField
                {
                    Name = prop.Name,
                    Depth = depth,
                    ParentPath = parentPath,
                    FieldType = InferFieldType(prop.Value),
                    Value = prop.Value.Type == JTokenType.Object || prop.Value.Type == JTokenType.Array
                        ? string.Empty
                        : prop.Value.ToString()
                };

                if (prop.Value is JObject childObj)
                {
                    field.FieldType = FieldType.Object;
                    ParseJObject(childObj, field.Children, depth + 1, fullPath);
                }
                else if (prop.Value is JArray arr && arr.Count > 0 && arr[0] is JObject arrObj)
                {
                    field.FieldType = FieldType.Array;
                    ParseJObject(arrObj, field.Children, depth + 1, fullPath);
                }

                fields.Add(field);
            }
        }

        private static FieldType InferFieldType(JToken token)
        {
            return token.Type switch
            {
                JTokenType.Integer => FieldType.Integer,
                JTokenType.Float => FieldType.Number,
                JTokenType.Boolean => FieldType.Boolean,
                JTokenType.Date => FieldType.DateTime,
                JTokenType.Object => FieldType.Object,
                JTokenType.Array => FieldType.Array,
                JTokenType.String when Uri.TryCreate(token.ToString(), UriKind.Absolute, out _) => FieldType.Uri,
                JTokenType.String when token.ToString().Contains('@') => FieldType.Email,
                _ => FieldType.String
            };
        }

        private static FieldType MapSchemaType(JsonSchemaProperty prop)
        {
            var format = prop.Format;
            var type = prop.Type;

            if (!string.IsNullOrEmpty(format))
            {
                return format.ToLower() switch
                {
                    "date-time" or "date" => FieldType.DateTime,
                    "email" => FieldType.Email,
                    "uri" or "url" => FieldType.Uri,
                    _ => FieldType.String
                };
            }

            return type switch
            {
                JsonObjectType.Integer => FieldType.Integer,
                JsonObjectType.Number => FieldType.Number,
                JsonObjectType.Boolean => FieldType.Boolean,
                JsonObjectType.Object => FieldType.Object,
                JsonObjectType.Array => FieldType.Array,
                _ => FieldType.String
            };
        }

        private static FieldType MapTypeString(string type, string? format)
        {
            if (!string.IsNullOrEmpty(format))
            {
                return format.ToLower() switch
                {
                    "date-time" or "date" => FieldType.DateTime,
                    "email" => FieldType.Email,
                    "uri" or "url" => FieldType.Uri,
                    _ => FieldType.String
                };
            }

            return type.ToLower() switch
            {
                "integer" => FieldType.Integer,
                "number" => FieldType.Number,
                "boolean" => FieldType.Boolean,
                "object" => FieldType.Object,
                "array" => FieldType.Array,
                _ => FieldType.String
            };
        }

        private static string GetPlaceholder(JsonSchemaProperty prop)
        {
            if (prop.Example != null) return prop.Example.ToString() ?? string.Empty;
            if (prop.Default != null) return prop.Default.ToString() ?? string.Empty;
            return prop.Type switch
            {
                JsonObjectType.Integer => "0",
                JsonObjectType.Number => "0.0",
                JsonObjectType.Boolean => "true/false",
                _ => string.Empty
            };
        }

        private static string GetDefaultValue(JsonSchemaProperty prop)
        {
            if (prop.Default != null) return prop.Default.ToString() ?? string.Empty;
            if (prop.Example != null) return prop.Example.ToString() ?? string.Empty;
            return string.Empty;
        }

        /// <summary>
        /// Build a JObject from the fields for sending as payload.
        /// </summary>
        public static JObject BuildPayload(ObservableCollection<PayloadField> fields)
        {
            var obj = new JObject();

            foreach (var field in fields)
            {
                AddFieldToObject(obj, field);
            }

            return obj;
        }

        private static void AddFieldToObject(JObject obj, PayloadField field)
        {
            if (field.FieldType == FieldType.Object && field.Children.Count > 0)
            {
                var childObj = new JObject();
                foreach (var child in field.Children)
                {
                    AddFieldToObject(childObj, child);
                }
                obj[field.Name] = childObj;
            }
            else if (field.FieldType == FieldType.Array && field.Children.Count > 0)
            {
                var childObj = new JObject();
                foreach (var child in field.Children)
                {
                    AddFieldToObject(childObj, child);
                }
                obj[field.Name] = new JArray(childObj);
            }
            else
            {
                obj[field.Name] = ConvertValue(field);
            }
        }

        private static JToken ConvertValue(PayloadField field)
        {
            var value = field.Value;

            if (string.IsNullOrEmpty(value))
                return JValue.CreateNull();

            return field.FieldType switch
            {
                FieldType.Integer when int.TryParse(value, out var i) => new JValue(i),
                FieldType.Integer when long.TryParse(value, out var l) => new JValue(l),
                FieldType.Number when double.TryParse(value, out var d) => new JValue(d),
                FieldType.Boolean when bool.TryParse(value, out var b) => new JValue(b),
                _ => new JValue(value)
            };
        }
    }
}
