using System;
using System.Collections.Generic;
using System.Data.SQLite;
using XXT.Domain;

namespace XXT.Data
{
    public class SqliteRecipeRepository : IRecipeRepository
    {
        private readonly Db _db;

        public SqliteRecipeRepository(Db db)
        {
            _db = db;
        }

        public IList<Recipe> GetAll(bool includeSteps = false)
        {
            var list = new List<Recipe>();
            using (var conn = _db.Open())
            {
                using (var cmd = new SQLiteCommand("SELECT * FROM Recipes ORDER BY Id", conn))
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read()) list.Add(Map(r));
                }
                if (includeSteps && list.Count > 0)
                {
                    foreach (var recipe in list)
                    {
                        recipe.Steps = LoadSteps(conn, recipe.Id);
                    }
                }
            }
            return list;
        }

        public Recipe GetById(long id)
        {
            using (var conn = _db.Open())
            {
                Recipe recipe = null;
                using (var cmd = new SQLiteCommand("SELECT * FROM Recipes WHERE Id=@id", conn))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read()) recipe = Map(r);
                    }
                }
                if (recipe != null) recipe.Steps = LoadSteps(conn, recipe.Id);
                return recipe;
            }
        }

        public long Save(Recipe recipe)
        {
            recipe.UpdatedAt = DateTime.Now;
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                if (recipe.Id <= 0)
                {
                    using (var cmd = new SQLiteCommand(@"INSERT INTO Recipes(Name,Model,Version,Description,TargetTemp,Tolerance,TotalMinutes,Enabled,UpdatedAt,UpdatedBy)
VALUES(@Name,@Model,@Version,@Description,@TargetTemp,@Tolerance,@TotalMinutes,@Enabled,@UpdatedAt,@UpdatedBy); SELECT last_insert_rowid();", conn))
                    {
                        BindRecipe(cmd, recipe);
                        recipe.Id = (long)cmd.ExecuteScalar();
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"UPDATE Recipes SET Name=@Name,Model=@Model,Version=@Version,Description=@Description,
TargetTemp=@TargetTemp,Tolerance=@Tolerance,TotalMinutes=@TotalMinutes,Enabled=@Enabled,UpdatedAt=@UpdatedAt,UpdatedBy=@UpdatedBy WHERE Id=@Id", conn))
                    {
                        BindRecipe(cmd, recipe);
                        cmd.Parameters.AddWithValue("@Id", recipe.Id);
                        cmd.ExecuteNonQuery();
                    }
                    using (var cmd = new SQLiteCommand("DELETE FROM RecipeSteps WHERE RecipeId=@id", conn))
                    {
                        cmd.Parameters.AddWithValue("@id", recipe.Id);
                        cmd.ExecuteNonQuery();
                    }
                }

                if (recipe.Steps != null)
                {
                    var seq = 0;
                    foreach (var step in recipe.Steps)
                    {
                        seq++;
                        step.Seq = seq;
                        step.RecipeId = recipe.Id;
                        using (var cmd = new SQLiteCommand(@"INSERT INTO RecipeSteps(RecipeId,Seq,Name,DurationSeconds,SetTemperature,SetVoltage,SetCurrent,LoadOn,Remark)
VALUES(@RecipeId,@Seq,@Name,@DurationSeconds,@SetTemperature,@SetVoltage,@SetCurrent,@LoadOn,@Remark)", conn))
                        {
                            cmd.Parameters.AddWithValue("@RecipeId", recipe.Id);
                            cmd.Parameters.AddWithValue("@Seq", step.Seq);
                            cmd.Parameters.AddWithValue("@Name", step.Name ?? string.Empty);
                            cmd.Parameters.AddWithValue("@DurationSeconds", step.DurationSeconds);
                            cmd.Parameters.AddWithValue("@SetTemperature", step.SetTemperature);
                            cmd.Parameters.AddWithValue("@SetVoltage", step.SetVoltage);
                            cmd.Parameters.AddWithValue("@SetCurrent", step.SetCurrent);
                            cmd.Parameters.AddWithValue("@LoadOn", step.LoadOn ? 1 : 0);
                            cmd.Parameters.AddWithValue("@Remark", step.Remark ?? string.Empty);
                            cmd.ExecuteNonQuery();
                        }
                    }
                }
                tx.Commit();
            }
            return recipe.Id;
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = new SQLiteCommand("DELETE FROM RecipeSteps WHERE RecipeId=@id", conn))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = new SQLiteCommand("DELETE FROM Recipes WHERE Id=@id", conn))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        private static List<RecipeStep> LoadSteps(SQLiteConnection conn, long recipeId)
        {
            var steps = new List<RecipeStep>();
            using (var cmd = new SQLiteCommand("SELECT * FROM RecipeSteps WHERE RecipeId=@id ORDER BY Seq", conn))
            {
                cmd.Parameters.AddWithValue("@id", recipeId);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        steps.Add(new RecipeStep
                        {
                            Id = r.GetInt64(0),
                            RecipeId = r.GetInt64(1),
                            Seq = (int)r.GetInt64(2),
                            Name = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                            DurationSeconds = (int)r.GetInt64(4),
                            SetTemperature = r.GetDouble(5),
                            SetVoltage = r.GetDouble(6),
                            SetCurrent = r.GetDouble(7),
                            LoadOn = r.GetInt64(8) != 0,
                            Remark = r.IsDBNull(9) ? string.Empty : r.GetString(9)
                        });
                    }
                }
            }
            return steps;
        }

        private static void BindRecipe(SQLiteCommand cmd, Recipe recipe)
        {
            cmd.Parameters.AddWithValue("@Name", recipe.Name ?? string.Empty);
            cmd.Parameters.AddWithValue("@Model", recipe.Model ?? string.Empty);
            cmd.Parameters.AddWithValue("@Version", recipe.Version ?? string.Empty);
            cmd.Parameters.AddWithValue("@Description", recipe.Description ?? string.Empty);
            cmd.Parameters.AddWithValue("@TargetTemp", recipe.TargetTemp);
            cmd.Parameters.AddWithValue("@Tolerance", recipe.Tolerance);
            cmd.Parameters.AddWithValue("@TotalMinutes", recipe.TotalMinutes);
            cmd.Parameters.AddWithValue("@Enabled", recipe.Enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("@UpdatedAt", DateUtil.ToDb(recipe.UpdatedAt));
            cmd.Parameters.AddWithValue("@UpdatedBy", recipe.UpdatedBy ?? string.Empty);
        }

        private static Recipe Map(SQLiteDataReader r)
        {
            return new Recipe
            {
                Id = r.GetInt64(0),
                Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                Model = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                Version = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Description = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                TargetTemp = r.GetDouble(5),
                Tolerance = r.GetDouble(6),
                TotalMinutes = (int)r.GetInt64(7),
                Enabled = r.GetInt64(8) != 0,
                UpdatedAt = DateUtil.FromDb(r.IsDBNull(9) ? null : r.GetString(9)),
                UpdatedBy = r.IsDBNull(10) ? string.Empty : r.GetString(10),
                Steps = new List<RecipeStep>()
            };
        }
    }
}
