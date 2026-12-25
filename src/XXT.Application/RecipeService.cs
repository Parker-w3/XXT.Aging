using System;
using System.Collections.Generic;
using System.Linq;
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
            if (recipe.Steps != null)
            {
                var seq = 0;
                foreach (var step in recipe.Steps)
                {
                    seq++;
                    if (step.DurationSeconds <= 0) { error = "第 " + seq + " 步时长必须大于 0 秒"; return 0; }
                }
            }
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
    }
}
