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
                        recipe.NormalizeLegacy();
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
                if (recipe != null)
                {
                    recipe.Steps = LoadSteps(conn, recipe.Id);
                    recipe.NormalizeLegacy();
                }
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
                    using (var cmd = new SQLiteCommand(@"INSERT INTO Recipes(Name,Model,Version,Description,TargetTemp,Tolerance,TotalMinutes,Enabled,UpdatedAt,UpdatedBy,
MinVoltage,MaxVoltage,MinCurrent,MaxCurrent,MinTemp,MaxTemp,MinHumidity,MaxHumidity,RequireLit,CanActionsJson,BarcodeRule,BarcodeLength)
VALUES(@Name,@Model,@Version,@Description,@TargetTemp,@Tolerance,@TotalMinutes,@Enabled,@UpdatedAt,@UpdatedBy,
@MinVoltage,@MaxVoltage,@MinCurrent,@MaxCurrent,@MinTemp,@MaxTemp,@MinHumidity,@MaxHumidity,@RequireLit,@CanActionsJson,@BarcodeRule,@BarcodeLength); SELECT last_insert_rowid();", conn))
                    {
                        BindRecipe(cmd, recipe);
                        recipe.Id = (long)cmd.ExecuteScalar();
                    }
                }
                else
                {
                    using (var cmd = new SQLiteCommand(@"UPDATE Recipes SET Name=@Name,Model=@Model,Version=@Version,Description=@Description,
TargetTemp=@TargetTemp,Tolerance=@Tolerance,TotalMinutes=@TotalMinutes,Enabled=@Enabled,UpdatedAt=@UpdatedAt,UpdatedBy=@UpdatedBy,
MinVoltage=@MinVoltage,MaxVoltage=@MaxVoltage,MinCurrent=@MinCurrent,MaxCurrent=@MaxCurrent,MinTemp=@MinTemp,MaxTemp=@MaxTemp,
MinHumidity=@MinHumidity,MaxHumidity=@MaxHumidity,RequireLit=@RequireLit,CanActionsJson=@CanActionsJson,BarcodeRule=@BarcodeRule,BarcodeLength=@BarcodeLength WHERE Id=@Id", conn))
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
                        using (var cmd = new SQLiteCommand(@"INSERT INTO RecipeSteps(RecipeId,Seq,Name,DurationSeconds,SetTemperature,SetVoltage,SetCurrent,LoadOn,Remark,
SetHumidity,LoopStartSeq,LoopCount,ChannelScope,CanEnable,
MinVoltage,MaxVoltage,MinCurrent,MaxCurrent,MinTemp,MaxTemp,MinHumidity,MaxHumidity,RequireLit,CanActionsJson)
VALUES(@RecipeId,@Seq,@Name,@DurationSeconds,@SetTemperature,@SetVoltage,@SetCurrent,@LoadOn,@Remark,
@SetHumidity,@LoopStartSeq,@LoopCount,@ChannelScope,@CanEnable,
@MinVoltage,@MaxVoltage,@MinCurrent,@MaxCurrent,@MinTemp,@MaxTemp,@MinHumidity,@MaxHumidity,@RequireLit,@CanActionsJson)", conn))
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
                            cmd.Parameters.AddWithValue("@SetHumidity", step.SetHumidity);
                            cmd.Parameters.AddWithValue("@LoopStartSeq", step.LoopStartSeq);
                            cmd.Parameters.AddWithValue("@LoopCount", step.LoopCount);
                            cmd.Parameters.AddWithValue("@ChannelScope", step.ChannelScope ?? string.Empty);
                            cmd.Parameters.AddWithValue("@CanEnable", step.CanEnable ? 1 : 0);
                            cmd.Parameters.AddWithValue("@MinVoltage", step.MinVoltage);
                            cmd.Parameters.AddWithValue("@MaxVoltage", step.MaxVoltage);
                            cmd.Parameters.AddWithValue("@MinCurrent", step.MinCurrent);
                            cmd.Parameters.AddWithValue("@MaxCurrent", step.MaxCurrent);
                            cmd.Parameters.AddWithValue("@MinTemp", step.MinTemp);
                            cmd.Parameters.AddWithValue("@MaxTemp", step.MaxTemp);
                            cmd.Parameters.AddWithValue("@MinHumidity", step.MinHumidity);
                            cmd.Parameters.AddWithValue("@MaxHumidity", step.MaxHumidity);
                            cmd.Parameters.AddWithValue("@RequireLit", step.RequireLit ? 1 : 0);
                            cmd.Parameters.AddWithValue("@CanActionsJson", step.CanActionsJson ?? "[]");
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
                            Id = r.GetInt64(r.GetOrdinal("Id")),
                            RecipeId = r.GetInt64(r.GetOrdinal("RecipeId")),
                            Seq = (int)r.GetInt64(r.GetOrdinal("Seq")),
                            Name = Str(r, "Name"),
                            DurationSeconds = (int)r.GetInt64(r.GetOrdinal("DurationSeconds")),
                            SetTemperature = Dbl(r, "SetTemperature"),
                            SetVoltage = Dbl(r, "SetVoltage"),
                            SetCurrent = Dbl(r, "SetCurrent"),
                            LoadOn = r.GetInt64(r.GetOrdinal("LoadOn")) != 0,
                            Remark = Str(r, "Remark"),
                            SetHumidity = Dbl(r, "SetHumidity"),
                            LoopStartSeq = (int)r.GetInt64(r.GetOrdinal("LoopStartSeq")),
                            LoopCount = (int)r.GetInt64(r.GetOrdinal("LoopCount")),
                            ChannelScope = Str(r, "ChannelScope"),
                            CanEnable = r.GetInt64(r.GetOrdinal("CanEnable")) != 0,
                            MinVoltage = Dbl(r, "MinVoltage"),
                            MaxVoltage = Dbl(r, "MaxVoltage"),
                            MinCurrent = Dbl(r, "MinCurrent"),
                            MaxCurrent = Dbl(r, "MaxCurrent"),
                            MinTemp = Dbl(r, "MinTemp"),
                            MaxTemp = Dbl(r, "MaxTemp"),
                            MinHumidity = Dbl(r, "MinHumidity"),
                            MaxHumidity = Dbl(r, "MaxHumidity"),
                            RequireLit = r.GetInt64(r.GetOrdinal("RequireLit")) != 0,
                            CanActionsJson = Str(r, "CanActionsJson")
                        });
                    }
                }
            }
            return steps;
        }

        private static string Str(SQLiteDataReader r, string column)
        {
            var i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? string.Empty : r.GetString(i);
        }

        private static double Dbl(SQLiteDataReader r, string column)
        {
            var i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? 0 : r.GetDouble(i);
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
            cmd.Parameters.AddWithValue("@MinVoltage", recipe.MinVoltage);
            cmd.Parameters.AddWithValue("@MaxVoltage", recipe.MaxVoltage);
            cmd.Parameters.AddWithValue("@MinCurrent", recipe.MinCurrent);
            cmd.Parameters.AddWithValue("@MaxCurrent", recipe.MaxCurrent);
            cmd.Parameters.AddWithValue("@MinTemp", recipe.MinTemp);
            cmd.Parameters.AddWithValue("@MaxTemp", recipe.MaxTemp);
            cmd.Parameters.AddWithValue("@MinHumidity", recipe.MinHumidity);
            cmd.Parameters.AddWithValue("@MaxHumidity", recipe.MaxHumidity);
            cmd.Parameters.AddWithValue("@RequireLit", recipe.RequireLit ? 1 : 0);
            cmd.Parameters.AddWithValue("@CanActionsJson", recipe.CanActionsJson ?? "[]");
            cmd.Parameters.AddWithValue("@BarcodeRule", recipe.BarcodeRule ?? string.Empty);
            cmd.Parameters.AddWithValue("@BarcodeLength", recipe.BarcodeLength);
        }

        private static Recipe Map(SQLiteDataReader r)
        {
            return new Recipe
            {
                Id = r.GetInt64(r.GetOrdinal("Id")),
                Name = Str(r, "Name"),
                Model = Str(r, "Model"),
                Version = Str(r, "Version"),
                Description = Str(r, "Description"),
                TargetTemp = Dbl(r, "TargetTemp"),
                Tolerance = Dbl(r, "Tolerance"),
                TotalMinutes = (int)r.GetInt64(r.GetOrdinal("TotalMinutes")),
                Enabled = r.GetInt64(r.GetOrdinal("Enabled")) != 0,
                UpdatedAt = DateUtil.FromDb(r.IsDBNull(r.GetOrdinal("UpdatedAt")) ? null : r.GetString(r.GetOrdinal("UpdatedAt"))),
                UpdatedBy = Str(r, "UpdatedBy"),
                MinVoltage = Dbl(r, "MinVoltage"),
                MaxVoltage = Dbl(r, "MaxVoltage"),
                MinCurrent = Dbl(r, "MinCurrent"),
                MaxCurrent = Dbl(r, "MaxCurrent"),
                MinTemp = Dbl(r, "MinTemp"),
                MaxTemp = Dbl(r, "MaxTemp"),
                MinHumidity = Dbl(r, "MinHumidity"),
                MaxHumidity = Dbl(r, "MaxHumidity"),
                RequireLit = r.GetInt64(r.GetOrdinal("RequireLit")) != 0,
                CanActionsJson = Str(r, "CanActionsJson"),
                BarcodeRule = Str(r, "BarcodeRule"),
                BarcodeLength = (int)r.GetInt64(r.GetOrdinal("BarcodeLength")),
                Steps = new List<RecipeStep>()
            };
        }
    }
}
