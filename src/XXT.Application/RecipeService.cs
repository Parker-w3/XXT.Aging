using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using XXT.Domain;
using XXT.Infrastructure;

namespace XXT.Application
{
    public class RecipeService
    {
        private readonly IRecipeRepository _recipes;

        public RecipeService(IRecipeRepository recipes)
        {
            _recipes = recipes;
        }

        public IList<Recipe> GetAll(bool includeSteps = false)
        {
            return _recipes.GetAll(includeSteps);
        }

        public Recipe GetById(long id)
        {
            return _recipes.GetById(id);
        }

        public IList<Recipe> GetEnabled()
        {
            return _recipes.GetAll(false).Where(r => r.Enabled).ToList();
        }

        public long Save(Recipe recipe, string operatorName, out string error)
        {
            error = null;
            if (recipe == null) { error = "配方为空"; return 0; }
            if (string.IsNullOrWhiteSpace(recipe.Name)) { error = "请填写配方名称"; return 0; }
            if (string.IsNullOrWhiteSpace(recipe.Model)) { error = "请填写适用机种"; return 0; }
            if (recipe.TargetTemp < 0 || recipe.TargetTemp > 150) { error = "目标温度应在 0~150℃ 之间"; return 0; }
            if (recipe.Tolerance < 0 || recipe.Tolerance > 20) { error = "温度公差应在 0~20℃ 之间"; return 0; }
            if (recipe.TotalMinutes <= 0) { error = "总时长必须大于 0"; return 0; }
            recipe.BarcodeRule = (recipe.BarcodeRule ?? string.Empty).Trim();
            if (recipe.BarcodeRule.Length > 64) { error = "条码规则长度不能超过 64 个字符"; return 0; }
            if (recipe.BarcodeLength < 0 || recipe.BarcodeLength > 128) { error = "条码长度应在 0~128 之间（0 表示不限制）"; return 0; }
            // 旧版配方级限值/CAN 指令先分发到步骤，再按步骤校验
            recipe.NormalizeLegacy();
            if (recipe.Steps != null)
            {
                var seq = 0;
                foreach (var step in recipe.Steps)
                {
                    seq++;
                    if (step.DurationSeconds <= 0) { error = "第 " + seq + " 步时长必须大于 0 秒"; return 0; }
                    if (step.SetHumidity < 0 || step.SetHumidity > 100) { error = "第 " + seq + " 步湿度应在 0~100%RH 之间"; return 0; }
                    if (!ValidateStepLimits(step, seq, out error)) return 0;
                    if (!string.IsNullOrWhiteSpace(step.CanActionsJson) && step.CanActionsJson.Trim() != "[]")
                    {
                        try { JsonConvert.DeserializeObject<List<RecipeCanAction>>(step.CanActionsJson); }
                        catch (Exception ex) { error = "第 " + seq + " 步 CAN 指令 JSON 格式错误: " + ex.Message; return 0; }
                    }
                }
                if (!ValidateLoops(recipe.Steps, out error)) return 0;
            }
            if (!ValidateLimits(recipe, out error)) return 0;
            recipe.UpdatedBy = operatorName ?? string.Empty;
            var id = _recipes.Save(recipe);
            Logger.Info("保存配方: " + recipe.Name + " (" + recipe.Model + ")");
            return id;
        }

        public void Delete(long id)
        {
            _recipes.Delete(id);
            Logger.Info("删除配方 Id=" + id);
        }

        private static bool ValidateStepLimits(RecipeStep step, int seq, out string error)
        {
            error = null;
            if (step.MinVoltage < 0 || step.MaxVoltage < 0 || step.MinCurrent < 0 || step.MaxCurrent < 0
                || step.MinTemp < 0 || step.MaxTemp < 0 || step.MinHumidity < 0 || step.MaxHumidity < 0)
            {
                error = "第 " + seq + " 步判定上下限不能为负数（0 表示不判定）";
                return false;
            }
            if (step.MinVoltage > 0 && step.MaxVoltage > 0 && step.MinVoltage > step.MaxVoltage) { error = "第 " + seq + " 步电压下限不能大于上限"; return false; }
            if (step.MinCurrent > 0 && step.MaxCurrent > 0 && step.MinCurrent > step.MaxCurrent) { error = "第 " + seq + " 步电流下限不能大于上限"; return false; }
            if (step.MinTemp > 0 && step.MaxTemp > 0 && step.MinTemp > step.MaxTemp) { error = "第 " + seq + " 步温度下限不能大于上限"; return false; }
            if (step.MinHumidity > 0 && step.MaxHumidity > 0 && step.MinHumidity > step.MaxHumidity) { error = "第 " + seq + " 步湿度下限不能大于上限"; return false; }
            return true;
        }

        private static bool ValidateLimits(Recipe recipe, out string error)
        {
            error = null;
            if (recipe.MinVoltage < 0 || recipe.MaxVoltage < 0 || recipe.MinCurrent < 0 || recipe.MaxCurrent < 0
                || recipe.MinTemp < 0 || recipe.MaxTemp < 0 || recipe.MinHumidity < 0 || recipe.MaxHumidity < 0)
            {
                error = "判定上下限不能为负数（0 表示不启用）";
                return false;
            }
            if (recipe.MinVoltage > 0 && recipe.MaxVoltage > 0 && recipe.MinVoltage > recipe.MaxVoltage) { error = "电压下限不能大于上限"; return false; }
            if (recipe.MinCurrent > 0 && recipe.MaxCurrent > 0 && recipe.MinCurrent > recipe.MaxCurrent) { error = "电流下限不能大于上限"; return false; }
            if (recipe.MinTemp > 0 && recipe.MaxTemp > 0 && recipe.MinTemp > recipe.MaxTemp) { error = "温度下限不能大于上限"; return false; }
            if (recipe.MinHumidity > 0 && recipe.MaxHumidity > 0 && recipe.MinHumidity > recipe.MaxHumidity) { error = "湿度下限不能大于上限"; return false; }
            return true;
        }

        /// <summary>段循环校验：起始步骤有效、不嵌套；展开后步骤数不超过 2000。</summary>
        private static bool ValidateLoops(IList<RecipeStep> steps, out string error)
        {
            error = null;
            for (var i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                var seq = i + 1;
                if (s.LoopCount > 1)
                {
                    if (s.LoopStartSeq < 1 || s.LoopStartSeq > seq)
                    {
                        error = "第 " + seq + " 步循环起始步骤无效（应为 1~" + seq + "）";
                        return false;
                    }
                    for (var k = s.LoopStartSeq - 1; k < i; k++)
                    {
                        if (steps[k].LoopCount > 1)
                        {
                            error = "第 " + seq + " 步所在循环块内包含另一个循环（第 " + (k + 1) + " 步），不支持嵌套循环";
                            return false;
                        }
                    }
                }
            }
            var expanded = 0;
            for (var i = 0; i < steps.Count; i++)
            {
                expanded += 1;
                var loops = steps[i].LoopCount > 1 ? steps[i].LoopCount : 1;
                if (loops > 1) expanded += (i - (steps[i].LoopStartSeq - 1) + 1) * (loops - 1);
                if (expanded > 2000) { error = "循环展开后步骤数超过 2000，请减少循环次数"; return false; }
            }
            return true;
        }

        /// <summary>导出程序文件（.xprog.json，含步骤/限值/CAN 指令）。</summary>
        public void ExportProgram(Recipe recipe, string filePath)
        {
            if (recipe == null) throw new ArgumentNullException("recipe");
            var json = JsonConvert.SerializeObject(recipe, Formatting.Indented);
            File.WriteAllText(filePath, json, new UTF8Encoding(false));
            Logger.Info("配方程序已导出: " + filePath);
        }

        /// <summary>导入程序文件：返回新配方对象（Id 清零，保存时由仓储分配新 Id）。</summary>
        public Recipe ImportProgram(string filePath, out string error)
        {
            error = null;
            try
            {
                var recipe = JsonConvert.DeserializeObject<Recipe>(File.ReadAllText(filePath, Encoding.UTF8));
                if (recipe == null) { error = "程序文件内容为空"; return null; }
                recipe.Id = 0;
                if (recipe.Steps != null)
                {
                    foreach (var s in recipe.Steps) { s.Id = 0; s.RecipeId = 0; }
                }
                recipe.NormalizeLegacy();
                return recipe;
            }
            catch (Exception ex)
            {
                error = "程序文件解析失败: " + ex.Message;
                return null;
            }
        }
    }
}
