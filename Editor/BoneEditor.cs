/*
 * Copyright (C) 2025 Victor Soupday
 * This file is part of CC_Unity_Tools <https://github.com/soupday/CC_Unity_Tools>
 *
 * CC_Unity_Tools is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * CC_Unity_Tools is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with CC_Unity_Tools.  If not, see <https://www.gnu.org/licenses/>.
 */

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Formatting = Newtonsoft.Json.Formatting;
#if UNITY_6000_3_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace Reallusion.Import
{

#if UNITY_6000_3_OR_NEWER
    [NoAutoStaticsCleanup]
#endif
    public class BoneEditor : EditorWindow
    {
        #region Utils
        public static void SetupBoneDriverReflection(GameObject obj, SkinnedMeshRenderer smr, string jsonPath, GameObject sourceObject, bool bonesEnable, bool expressionEnable, bool constrainEnable)
        {
            TextAsset jsonAsset = null;

            if (File.Exists(jsonPath))
                jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
            else { Util.LogWarn($"Provided jsonPath: {jsonPath} is incorrect"); return; }

            ExpressionGlossary glossary = BuildExpressionGlossary(sourceObject, smr, jsonAsset.text);
            string glossarySetupString = JsonConvert.SerializeObject(glossary);

            List<UpdateConstraint> constraintList = BuildConstraintList(smr, jsonAsset.text);
            string constraintSetupString = string.Empty;
            bool constrain = false;
            if (constraintList.Count > 0)
            {
                constraintSetupString = JsonConvert.SerializeObject(constraintList);
                constrain = constrainEnable;
            }

            SetupBoneDriver(AddBoneDriver(obj), glossarySetupString, constraintSetupString, bonesEnable, expressionEnable, constrain);
        }

        public static Component AddBoneDriverToBaseBody(GameObject rootObject, bool drive, bool transpose)
        {
            // check that the object is a prefab
            GameObject instanceRoot = Util.GetScenePrefabInstanceRoot(rootObject);
            GameObject prefabSource = PrefabUtility.GetCorrespondingObjectFromSource(instanceRoot);
            if (prefabSource)
                if (!AssetDatabase.GetAssetPath(prefabSource).iEndsWith(".prefab")) return null;

            // find the json file
            string folder = Util.GetCharacterFolder(prefabSource, out string name);

            TextAsset jsonAsset = null;
            if (Util.HasJSONAsset(folder, name))
            {
                string jsonPath = Path.Combine(folder, name + ".json");
                jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
            }

            // find the base body
            Component boneDriver = null;
            SkinnedMeshRenderer smr = null;
            //GameObject go = FindNamedObjectInHierarchy(rootObject, "CC_Base_Body");
            GameObject go = RL.FindExpressionSourceMesh(instanceRoot);
            if (go != null)
            {
                Util.LogInfo($"Adding BoneDriver to {go.name}");
                boneDriver = AddBoneDriver(go);
                smr = go.GetComponent<SkinnedMeshRenderer>();
            }
            else
            {
                Util.LogInfo("No expression source mesh found for bone driver!");
                return null;
            }

            if (boneDriver && smr && jsonAsset && go)
            {
                ExpressionGlossary glossary = BuildExpressionGlossary(rootObject, smr, jsonAsset.text);
                string jsonSetupString = JsonConvert.SerializeObject(glossary);

                List<UpdateConstraint> constraintList = BuildConstraintList(smr, jsonAsset.text);
                string constraintSetupString = string.Empty;
                bool constrain = false;
                if (constraintList.Count > 0)
                {
                    constraintSetupString = JsonConvert.SerializeObject(constraintList);
                    constrain = true;
                }

                SetupBoneDriver(boneDriver, jsonSetupString, constraintSetupString, drive, transpose, constrain);
            }

            return boneDriver;
        }

        public static GameObject FindNamedObjectInHierarchy(GameObject rootObject, string search)
        {
            Transform[] objs = rootObject.GetComponentsInChildren<Transform>();
            foreach (var o in objs)
            {
                if (o.name.ToLower() == search.ToLower()) return o.gameObject;
            }
            return null;
        }

        public static Component AddBoneDriver(GameObject obj)
        {
            Component boneDriver = null;

            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("SetupBoneDriver cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return boneDriver;
                }
            }

            boneDriver = obj.GetComponent(BoneDriver);
            if (boneDriver == null)
                boneDriver = obj.AddComponent(BoneDriver);

            return boneDriver;
        }

        private static void SetupBoneDriver(Component boneDriver, string glossarySetupString, string constraintSetupString, bool bonesEnable, bool expressionEnable, bool constrainEnable)
        {
            MethodInfo SetupBoneDriver = null;
            if (boneDriver != null)
            {
                SetupBoneDriver = boneDriver.GetType().GetMethod("SetupFromJson",
                                    BindingFlags.Public | BindingFlags.Instance,
                                    null,
                                    CallingConventions.Any,
                                    new Type[] { typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool) },
                                    null);

                if (SetupBoneDriver == null)
                {
                    Util.LogWarn("SetupBoneDriver MethodInfo cannot be determined");
                    return;
                }
            }
            else
            {
                Util.LogWarn("SetupBoneDriver cannot find the <BoneDriver> component. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                return;
            }

            try
            {
                SetupBoneDriver.Invoke(boneDriver, new object[] { glossarySetupString, constraintSetupString, bonesEnable, expressionEnable, constrainEnable, Importer.DRIVE_HEAD_BONE });
            }
            catch
            {
                Util.LogWarn("SetupBoneDriver cannot invoke the method on the BoneDriver. Go to menu 'Reallusion -> Check for updates' and ensure the latest runtime package is installed.");
            }
        }

        public static void SetupBoneDriverFlags(GameObject boneDriverObject, bool bonesEnable, bool expressionEnable, bool constraintEnable)
        {
            Component boneDriver = null;

            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("SetupBoneDriverFlags cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return;
                }
            }

            boneDriver = boneDriverObject.GetComponent(BoneDriver);

            MethodInfo SetupBoneDriver = null;
            if (boneDriver != null)
            {
                SetupBoneDriver = boneDriver.GetType().GetMethod("SetupFlags",
                                    BindingFlags.Public | BindingFlags.Instance,
                                    null,
                                    CallingConventions.Any,
                                    new Type[] { typeof(bool), typeof(bool), typeof(bool) },
                                    null);

                if (SetupBoneDriver == null)
                {
                    Util.LogWarn("SetupBoneDriverFlags MethodInfo cannot be determined");
                    return;
                }
            }
            else
            {
                Util.LogWarn("SetupBoneDriverFlags cannot find the <BoneDriver> component. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                return;
            }

            try
            {
                SetupBoneDriver.Invoke(boneDriver, new object[] { bonesEnable, expressionEnable, constraintEnable });
            }
            catch
            {
                Util.LogWarn("SetupBoneDriverFlags cannot invoke the setup method on the BoneDriver. Go to menu 'Reallusion -> Check for updates' and ensure the latest runtime package is installed.");
            }
        }

        public static string[] RetrieveBoneArray(GameObject obj)
        {
            string[] strings = new string[0];

            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("SetupLight cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return strings;
                }
                else
                {
                    Util.LogWarn("Found " + BoneDriver.GetType().ToString());
                }
            }

            Component boneDriver = obj.GetComponent(BoneDriver);
            if (boneDriver != null)
            {
                MethodInfo QueryBoneDriver = null;
                if (boneDriver != null)
                {
                    QueryBoneDriver = boneDriver.GetType().GetMethod("RetrieveBoneArray",
                                        BindingFlags.Public | BindingFlags.Instance,
                                        null,
                                        CallingConventions.Any,
                                        new Type[] { },
                                        null);

                    if (QueryBoneDriver == null)
                    {
                        Util.LogWarn("QueryBoneDriver MethodInfo cannot be determined");
                        return strings;
                    }
                }
                else
                {
                    Util.LogWarn("QueryBoneDriver cannot find the <BoneDriver> component. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return strings;
                }

                try
                {
                    var result = QueryBoneDriver.Invoke(boneDriver, new object[] { });
                    if (result != null)
                    {
                        strings = (string[])result;
                        return strings;
                    }
                }
                catch
                {
                    Util.LogWarn("RetrieveBoneArray cannot invoke the method on the BoneDriver. Go to menu 'Reallusion -> Check for updates' and ensure the latest runtime package is installed.");
                }
            }
            else
            {
                Util.LogWarn("Cannot find the <BoneDriver> component on CC_Base_Body. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
            }
            return strings;
        }

        public static Dictionary<string, List<string>> RetrieveBoneDictionary(GameObject obj)
        {
            Dictionary<string, List<string>> dict = new Dictionary<string, List<string>>();

            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("RetrieveBoneDictionary cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return dict;
                }
                else
                {
                    //Util.LogWarn("Found " + BoneDriver.GetType().ToString());
                }
            }

            Component boneDriver = obj.GetComponent(BoneDriver);
            if (boneDriver != null)
            {
                MethodInfo QueryBoneDriver = null;
                if (boneDriver != null)
                {
                    QueryBoneDriver = boneDriver.GetType().GetMethod("RetrieveBoneDictionary",
                                        BindingFlags.Public | BindingFlags.Instance,
                                        null,
                                        CallingConventions.Any,
                                        new Type[] { },
                                        null);

                    if (QueryBoneDriver == null)
                    {
                        Util.LogWarn("QueryBoneDriver MethodInfo cannot be determined");
                        return dict;
                    }
                }
                else
                {
                    Util.LogWarn("QueryBoneDriver cannot find the <BoneDriver> component. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return dict;
                }

                try
                {
                    var result = QueryBoneDriver.Invoke(boneDriver, new object[] { });
                    if (result != null)
                    {
                        dict = (Dictionary<string, List<string>>)result;
                        return dict;
                    }
                }
                catch
                {
                    Util.LogWarn("RetrieveBoneDictionary cannot invoke the method on the BoneDriver. Go to menu 'Reallusion -> Check for updates' and ensure the latest runtime package is installed.");
                }
            }
            else
            {
                Util.LogWarn("Cannot find the <BoneDriver> component on CC_Base_Body. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
            }
            return dict;
        }

        public static GameObject GetBoneDriverGameObjectReflection(GameObject obj)
        {
            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("GetBoneDriverGameObjectReflection cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return null;
                }
                else
                {
                    //Util.LogWarn("Found " + BoneDriver.GetType().ToString());
                }
            }

            Component boneDriver = obj.GetComponentInChildren(BoneDriver);
            if (boneDriver != null)
            {
                return boneDriver.gameObject;
            }
            return null;
        }

        public static Component GetBoneDriverComponentReflection(GameObject obj)
        {
            Type BoneDriver = null;
            if (BoneDriver == null)
            {
                BoneDriver = Physics.GetTypeInAssemblies("Reallusion.Runtime.BoneDriver");
                if (BoneDriver == null)
                {
                    Util.LogWarn("GetBoneDriverGameObjectReflection cannot find the <BoneDriver> class. Go to menu 'Reallusion -> Check for updates' and install the latest runtime package.");
                    return null;
                }
                else
                {
                    //Util.LogWarn("Found " + BoneDriver.GetType().ToString());
                }
            }

            Component boneDriver = obj.GetComponentInChildren(BoneDriver);
            if (boneDriver != null)
            {
                return boneDriver;
            }
            return null;
        }

        public static List<string> GetExpressionBlendShapes(string jsonPath)
        {
            List<string> blendShapeNames = new List<string>();

            if (File.Exists(jsonPath))
            {
                TextAsset jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
                if (jsonAsset)
                {
                    Dictionary<string, Dictionary<string, BoneData>> expressions = ExtractExpressionData(jsonAsset.text);
                    foreach (var exp in expressions)
                    {
                        string blendShapeName = exp.Key;
                        blendShapeNames.Add(blendShapeName);
                    }
                }
            }
            return blendShapeNames;
        }

        public static Dictionary<string, Dictionary<string, BoneData>> ExtractExpressionData(string jsonString)
        {
            var result = new Dictionary<string, Dictionary<string, BoneData>>();
            var root = JObject.Parse(jsonString);

            foreach (var characterProp in root.Properties())
            {
                var characterObject = characterProp.Value["Object"];
                if (characterObject == null) continue;

                foreach (var modelProp in characterObject.Children<JProperty>())
                {
                    var expressionToken = modelProp.Value["Expression"];
                    if (expressionToken == null) continue;

                    foreach (var expressionProp in expressionToken.Children<JProperty>())
                    {
                        string expressionName = CheckExpressionName(expressionProp.Name);
                        var bones = expressionProp.Value["Bones"] as JObject;
                        if (bones == null) continue;

                        var boneDict = new Dictionary<string, BoneData>();

                        foreach (var boneProp in bones.Properties())
                        {
                            string boneName = boneProp.Name;
                            var boneData = boneProp.Value;

                            var translate = boneData["Translate"]?.ToObject<float[]>();
                            var rotation = boneData["Rotation"]?.ToObject<float[]>();

                            if (translate?.Length == 3 && rotation?.Length == 4)
                            {
                                boneDict[boneName] = new BoneData
                                {
                                    Translate = new Vector3(-translate[0], translate[1], translate[2]) * 0.01f,
                                    Rotation = new Vector4(rotation[0], -rotation[1], -rotation[2], rotation[3])
                                };
                            }
                        }

                        if (boneDict.Count > 0)
                            result[expressionName] = boneDict;
                    }
                }
            }
            return result;
        }

        public static List<JsonConstraint> ExtractConstraintData(string jsonString)
        {
            var constraints = new List<JsonConstraint>();

            var root = JObject.Parse(jsonString);

            foreach (var characterProp in root.Properties())
            {
                var characterObject = characterProp.Value["Object"];
                if (characterObject == null) continue;

                foreach (var modelProp in characterObject.Children<JProperty>())
                {
                    var constraintToken = modelProp.Value["Constraint"] as JObject;
                    if (constraintToken == null) continue;

                    foreach (var constraintProp in constraintToken.Properties())
                    {
                        string constraintName = constraintProp.Name;
                        var constraintData = constraintProp.Value;

                        var jc = new JsonConstraint(constraintName)
                        {
                            SourceChannels = constraintData["Source Channels"]?.ToObject<string[]>(),
                            TargetChannel = constraintData["Target Channel"]?.ToString(),
                            CurveMode = constraintData["Curve Mode"]?.ToString(),
                            Curve = constraintData["Curve"]?.ToObject<List<float[]>>(),
                            Mode = constraintData["Mode"]?.ToString()
                        };
                        constraints.Add(jc);
                    }
                }
            }
            /*
            foreach (var constraint in constraints)
            {
                Debug.Log($"Name: {constraint.ConstraintName} Source: {constraint.SourceChannels[0]} Target: {constraint.TargetChannel} Curve: {constraint.Curve[1][0]} {constraint.Curve[1][1]} curvemode: {constraint.CurveMode}");

                foreach (float[] fl in constraint.Curve)
                {
                    Debug.Log($"Curve: {fl[0]},{fl[1]}");
                }
            }
            */
            return constraints;
        }

        static Dictionary<string, string> RL_EXPRESSION_REMAP = new Dictionary<string, string>()
        {
            { "Ih", "IH" },
            { "Th", "TH" },
        };
        public static string CheckExpressionName(string expressionName)
        {
            if (RL_EXPRESSION_REMAP.TryGetValue(expressionName, out string trueName))
                return trueName;

            return expressionName;
        }

        static ExpressionGlossary BuildExpressionGlossary(GameObject sourceObject, SkinnedMeshRenderer smr, string json)
        {
            string[] exclusionFilter;
            //if (!Importer.DRIVE_HEAD_BONE)
            //    exclusionFilter = new string[] { "CC_Base_Head", "Head", "head" };
            //else
            exclusionFilter = new string[] { };

            Dictionary<string, Dictionary<string, BoneData>> expressions = ExtractExpressionData(json);
            List<string> badBones = new List<string>();
            //bool excludeBadBones = !Importer.DRIVE_BONE_MISSING_BLENDSHAPES;
            bool excludeBadBones = false;

            foreach (var exp in expressions)
            {
                int i = smr.sharedMesh.GetBlendShapeIndex(exp.Key);
                if (i == -1)
                {
                    string bones = "[ ";
                    foreach (var b in exp.Value)
                    {
                        if (!badBones.Contains(b.Key)) badBones.Add(b.Key);
                        bones += b.Key;
                        bones += " ";
                    }
                    bones += "]";
                    Util.LogWarn($"BlendShape {exp.Key} has bone deformation data {bones} but is absent in the model.");
                }
            }

            SkeletonBone[] skeleton = new SkeletonBone[0];
            Animator anim = sourceObject.GetComponentInChildren<Animator>();
            if (anim != null && anim.avatar != null)
            {
                Avatar avatar = anim.avatar;
                skeleton = avatar.humanDescription.skeleton;
            }

            ExpressionGlossary glossary = new ExpressionGlossary();
            bool hasVisemes = false;
            string[] visemeKeys = new string[] { "Open", "V_Open", "Explosive", "V_Explosive", "Dental_Lip", "V_Dental_Lip" };

            // build list of implicated bones and create a single ExpressionByBone for each bone with cached bindpose
            foreach (var expression in expressions)
            {
                if (visemeKeys.Contains(expression.Key)) hasVisemes = true;

                foreach (var bone in expression.Value)
                {
                    if ((excludeBadBones && badBones.Contains(bone.Key)) ||
                        exclusionFilter.Contains(bone.Key))
                        continue;

                    try
                    {
                        Vector3 skeletonPosition = skeleton.FirstOrDefault(x => x.name == bone.Key).position;
                        Quaternion skeletonRotation = skeleton.FirstOrDefault(x => x.name == bone.Key).rotation;

                        var matches = glossary.ExpressionsByBone.Where(p => p.BoneName == bone.Key);
                        if (matches.Count() == 0)
                            glossary.ExpressionsByBone.Add(new ExpressionByBone(bone.Key, skeletonPosition, skeletonRotation));
                    }
                    catch { Util.LogError("Error building ExpressionGlossary"); }
                }
            }

            // add each instance of Expression data for each bone as a list
            foreach (ExpressionByBone ebb in glossary.ExpressionsByBone)
            {
                foreach (var expression in expressions)
                {
                    foreach (var bone in expression.Value)
                    {
                        if (ebb.BoneName == bone.Key &&
                            !badBones.Contains(ebb.BoneName) &&
                            !exclusionFilter.Contains(ebb.BoneName))
                        {
                            bool isViseme = expression.Key.StartsWith("V_");
                            int index = smr.sharedMesh.GetBlendShapeIndex(expression.Key);
                            if (index >= 0)
                            {
                                ebb.Expressions.Add(new Expression(expression.Key, index, isViseme, bone.Value.Translate, bone.Value.Rotation));
                            }
                        }
                    }
                }
            }

            // viseme default bone expressions (from Neutral base)
            Dictionary<string, (Vector3, Vector4)> visemeDefaults = new Dictionary<string, (Vector3, Vector4)>()
            {
                { "V_Open", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.1391f, 0.99027f)) },
                { "Open", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.1391f, 0.99027f)) },
                { "Er", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.03546f, 0.99937f)) },
                { "Ih", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.021248f, 0.99977f)) },
                { "Ah", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.13919f, 0.990265f)) },
                { "Oh", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.084033f, 0.996462f)) },
                { "Th", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.028257f, 0.9996f)) },
                { "T_L_D_N", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.00997f, 0.9999f)) },
                { "K_G_H_NG", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.009107f, 0.999958f)) },
                { "AE", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.05678f, 0.99838f)) },
                { "R", (new Vector3(0f, 0f, 0f), new Vector4(0f, 0f, -0.014407f, 0.999896f)) },
            };

            if (!hasVisemes)
            {
                foreach (ExpressionByBone ebb in glossary.ExpressionsByBone)
                {
                    if (ebb.BoneName == "CC_Base_JawRoot")
                    {
                        foreach (var expression in visemeDefaults)
                        {
                            int index = smr.sharedMesh.GetBlendShapeIndex(expression.Key);
                            if (index >= 0)
                            {
                                ebb.Expressions.Add(new Expression(expression.Key, index, true,
                                                                   expression.Value.Item1,
                                                                   expression.Value.Item2));
                            }
                        }
                    }
                }
            }

            // remove entries that have no valid expressions (cant't be found on the SkinnedMeshRenderer) associated with the bone.
            try
            {
                int num = glossary.ExpressionsByBone.RemoveAll(x => x.Expressions.Count == 0 || x.Expressions == null);
                Util.LogWarn($"{num} bones with empty expressions removed from the expression glossary.");
            }
            catch (Exception e)
            {
                Util.LogError($"Failed to remove bones with empty valid expression lists. {e.Message}");
            }

            return glossary;
        }

        public static List<UpdateConstraint> BuildConstraintList(SkinnedMeshRenderer smr, string json)
        {
            List<JsonConstraint> jsonConstraints = ExtractConstraintData(json);

            List<UpdateConstraint> constraints = new List<UpdateConstraint>();
            foreach (var constraint in jsonConstraints)
            {
                int targetIndex = smr.sharedMesh.GetBlendShapeIndex(constraint.TargetChannel);
                if (targetIndex == -1) continue;

                List<int> sourceIndices = new List<int>();
                foreach (string sourceName in constraint.SourceChannels)
                {
                    int i = smr.sharedMesh.GetBlendShapeIndex(CheckExpressionName(sourceName));
                    if (i > -1)
                        sourceIndices.Add(i);
                }

                foreach (int sourceIndex in sourceIndices)
                {
                    //Debug.Log($"Constraint: Source: {sourceIndex} Target: {targetIndex} Mode: {constraint.Mode}");
                    constraints.Add(new UpdateConstraint(sourceIndex, targetIndex, constraint.Mode, constraint.Curve));
                }
            }
            return constraints;
        }

        public static Dictionary<string, List<string>> FindExcessBlendShapes(GameObject obj)
        {
            Dictionary<string, List<string>> dict = new Dictionary<string, List<string>>(); // dict is a map of the non driven blendshapes that are not common to the body or tongue and so must be kept

            SkinnedMeshRenderer[] renderers = obj.transform.parent.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>();

            List<string> drivenBlendShapeFilter = new List<string>();

            //string[] drivers = new string[] { "CC_Base_Body", "CC_Base_Tongue" };
            string[] drivers = new string[] { obj.name };
            foreach (string driver in drivers)
            {
                //List<string> coreBlendShapes = new List<string>();
                var smr = renderers.First(r => r.name == driver);
                for (int i = 0; i < smr.sharedMesh.blendShapeCount; i++)
                {
                    drivenBlendShapeFilter.Add(smr.sharedMesh.GetBlendShapeName(i));
                }
            }

            foreach (var renderer in renderers)
            {
                List<string> extraBlendShapes = new List<string>();
                for (int i = 0; i < renderer.sharedMesh.blendShapeCount; i++)
                {
                    if (!drivenBlendShapeFilter.Contains(renderer.sharedMesh.GetBlendShapeName(i)))
                    {
                        extraBlendShapes.Add(renderer.sharedMesh.GetBlendShapeName(i));
                    }
                }
                dict.Add(renderer.name, extraBlendShapes);
            }
            /*
            foreach (var d in dict)
            {
                Debug.Log(d.Key);
                foreach (var k in d.Value)
                {
                    Debug.Log($"    {k}");
                }
            }
            */
            return dict;
        }

        public static void LogBeautifiedJson(string jsonString)
        {
            JToken parsedJson = JToken.Parse(jsonString);
            string beautifiedJson = parsedJson.ToString(Formatting.Indented);
            Util.LogAlways(beautifiedJson);
        }
        #endregion Utils

        #region Class Data
        public class BoneData
        {
            public Vector3 Translate { get; set; }
            public Vector4 Rotation { get; set; }
        }

        // to be serialized to JSON
        [Serializable]
        public class ExpressionGlossary
        {
            public List<ExpressionByBone> ExpressionsByBone;

            public ExpressionGlossary()
            {
                ExpressionsByBone = new List<ExpressionByBone>();
            }
        }

        [Serializable]
        public class ExpressionByBone
        {
            public string BoneName;
            [JsonIgnore]
            public Transform BoneTransform;

            // bind pose data from skeleton avatar.humanDescription.skeleton
            public float[] RefPositionArr;
            public float[] RefRotationArr;

            [JsonIgnore]
            public Vector3 RefPosition;
            [JsonIgnore]
            public Quaternion RefRotation;

            public List<Expression> Expressions;

            public ExpressionByBone(string name, Vector3 position, Quaternion rotation)
            {
                Expressions = new List<Expression>();
                BoneName = name;
                RefPositionArr = new float[] { position.x, position.y, position.z };
                RefRotationArr = new float[] { rotation.x, rotation.y, rotation.z, rotation.w };
            }

            public Vector3 GetRefPosition()
            {
                return new Vector3(RefPositionArr[0], RefPositionArr[1], RefPositionArr[2]);
            }

            public Quaternion GetRefRotaion()
            {
                return new Quaternion(RefRotationArr[0], RefRotationArr[1], RefRotationArr[2], RefRotationArr[3]);
            }
        }

        [Serializable]
        public class Expression
        {
            public string ExpressionName;
            public int BlendShapeIndex;
            public bool isViseme;
            public bool isConstraint;

            public float[] TranslateArr;
            public float[] RotationArr;

            [JsonIgnore]
            public Vector3 Translate;
            [JsonIgnore]
            public Quaternion Rotation;

            public Expression(string name, int index, bool viseme, Vector3 translate, Vector4 rotation)
            {
                ExpressionName = name;
                BlendShapeIndex = index;
                isViseme = viseme;
                TranslateArr = new float[] { translate.x, translate.y, translate.z };
                RotationArr = new float[] { rotation.x, rotation.y, rotation.z, rotation.w };
                isConstraint = name.ToLower().StartsWith("c_");
            }

            public Vector3 GetTranslate()
            {
                return new Vector3(TranslateArr[0], TranslateArr[1], TranslateArr[2]);
            }

            public Quaternion GetRotaion()
            {
                return new Quaternion(RotationArr[0], RotationArr[1], RotationArr[2], RotationArr[3]);
            }
        }

        [Serializable]
        public class JsonConstraint
        {
            public string ConstraintName;
            public string[] SourceChannels;
            public string TargetChannel;
            public string CurveMode;
            public List<float[]> Curve;
            public string Mode;

            public JsonConstraint(string constraintName)
            {
                ConstraintName = constraintName;
            }
        }

        [Serializable]
        public enum UpdateMode
        {
            None = 0,
            Add = 1,
            Limit = 2,
        }

        public enum CurveMode
        {
            None = 0,
            Direct = 1,
            Proportional = 2,
            Sawtooth = 3,
        }

        [Serializable]
        public class UpdateConstraint
        {
            public int SourceIndex;
            public int TargetIndex;
            public UpdateMode UpdateMode;
            public CurveMode CurveMode;
            public float Gradient;

            public UpdateConstraint(int src, int tgt, string Mode, List<float[]> curve)
            {
                SourceIndex = src;
                TargetIndex = tgt;

                switch (Mode.ToLower())
                {
                    case "add":
                        {
                            UpdateMode = UpdateMode.Add;
                            break;
                        }
                    case "limit":
                        {
                            UpdateMode = UpdateMode.Limit;
                            break;
                        }
                    default:
                        {
                            UpdateMode = UpdateMode.None;
                            break;
                        }
                }


                List<Vector2> uniqueCurvePoints = new List<Vector2>(); // curve.Distinct().ToList();

                foreach (float[] curvePoint in curve)
                {
                    Vector2 point = new Vector2(curvePoint[0], curvePoint[1]);
                    if (!uniqueCurvePoints.Contains(point))
                    {
                        uniqueCurvePoints.Add(point);
                    }
                }
                /*
                foreach (Vector2 curvePoint in uniqueCurvePoints)
                {
                    Debug.Log($"Count: {uniqueCurvePoints.Count} x: {curvePoint[0]}, y: {curvePoint[1]}");
                }
                */
                if (uniqueCurvePoints.Count == 2)
                {
                    if (uniqueCurvePoints[0] == new Vector2(0f, 0f) && uniqueCurvePoints[1] == new Vector2(1f, 1f))
                    {
                        CurveMode = CurveMode.Direct;
                    }
                    else
                    {
                        Vector2 a = uniqueCurvePoints[0];
                        Vector2 b = uniqueCurvePoints[1];

                        if (Mathf.Approximately(a.x, b.x))
                        {
                            CurveMode = CurveMode.None;
                        }
                        else
                        {
                            CurveMode = CurveMode.Proportional;
                            Gradient = (b.y - a.y) / (b.x - a.x);
                        }
                    }
                }
                else if (uniqueCurvePoints.Count == 3)
                {
                    CurveMode = CurveMode.Sawtooth;
                }
                else
                {
                    CurveMode = CurveMode.None;
                }
            }
        }

        #endregion Class Data
    }
}
