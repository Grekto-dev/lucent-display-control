using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using LucentControl;

namespace LucentControl.Tests {
    class Program {
        private static int passed = 0;
        private static int failed = 0;

        private static void Run(string name, Action act) {
            try {
                act();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.Write("[PASS] ");
                Console.ResetColor();
                Console.WriteLine(name);
                passed++;
            } catch (Exception ex) {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Write("[FAIL] ");
                Console.ResetColor();
                Console.WriteLine(name + ": " + ex.Message);
                failed++;
            }
        }

        [STAThread]
        static int Main(string[] args) {
            Console.WriteLine("=================================================");
            Console.WriteLine("  LUCENT DISPLAY CONTROL - SUITE DE TESTES");
            Console.WriteLine("=================================================");

            // 1. Icon Tests
            Run("AppIcon: Carregamento do icone WPF", delegate {
                var icon = AppIcon.Wpf();
                if (icon == null) throw new Exception("Wpf() retornou null");
                var icon32 = AppIcon.Wpf(32);
                if (icon32 == null) throw new Exception("Wpf(32) retornou null");
            });

            Run("AppIcon: Carregamento do icone da bandeja (Tray)", delegate {
                using (var trayIcon = AppIcon.Tray()) {
                    if (trayIcon == null) throw new Exception("Tray() retornou null");
                    if (trayIcon.Width <= 0 || trayIcon.Height <= 0) throw new Exception("Dimensoes invalidas no TrayIcon");
                }
            });

            // 2. Config & Atomic Persistence Tests
            string tempDir = Path.Combine(Path.GetTempPath(), "LucentTest_" + Guid.NewGuid().ToString("N"));
            AppPaths.DataDirOverride = tempDir;

            Run("Config: Persistencia atomica e novas propriedades (AutoSave, AutoApply, StartupProfile)", delegate {
                AppConfig cfg = new AppConfig();
                cfg.Language = AppLanguage.Portuguese;
                cfg.AutoSave = true;
                cfg.AutoApplyProfile = true;
                cfg.StartupProfile = "Gaming";
                cfg.MinimizeOnClose = false;
                cfg.Save();

                AppConfig reloaded = AppConfig.Load();
                if (reloaded.Language != AppLanguage.Portuguese) throw new Exception("Language mismatch");
                if (!reloaded.AutoSave) throw new Exception("AutoSave mismatch");
                if (!reloaded.AutoApplyProfile) throw new Exception("AutoApplyProfile mismatch");
                if (reloaded.StartupProfile != "Gaming") throw new Exception("StartupProfile mismatch");
                if (reloaded.MinimizeOnClose) throw new Exception("MinimizeOnClose mismatch");
            });

            // 3. ProfileManager CRUD & RestoreDefaults
            Run("Profiles: Criacao, Sobrescrita e RestoreDefaults", delegate {
                ProfileManager pm = new ProfileManager();
                if (pm.Profiles.Count != 8) throw new Exception("Contagem de presets padrao incorreta: " + pm.Profiles.Count);

                // Modificar Standard
                DisplaySettings mod = new DisplaySettings();
                mod.Brightness = 0.77;
                mod.Contrast = 1.33;
                pm.SaveProfile("Standard", mod);
                UserProfile std = pm.Find("Standard");
                if (!pm.IsModified(std)) throw new Exception("Standard deveria estar marcado como IsModified");

                // Adicionar Custom
                pm.SaveProfile("MeuPerfilCustom", mod);
                if (!pm.Exists("MeuPerfilCustom")) throw new Exception("MeuPerfilCustom nao foi salvo");

                // RestoreDefaults
                pm.RestoreDefaults();
                std = pm.Find("Standard");
                if (pm.IsModified(std)) throw new Exception("Standard nao deveria mais estar modificado apos RestoreDefaults");
                if (!pm.Exists("MeuPerfilCustom")) throw new Exception("Perfil customizado deveria ser mantido apos RestoreDefaults");
            });

            // 4. Erase All Data
            Run("Data: Erase All Data (Factory Reset)", delegate {
                if (!File.Exists(AppPaths.ConfigFile)) throw new Exception("ConfigFile deveria existir antes do erase");
                AppPaths.DeleteAll();
                if (File.Exists(AppPaths.ConfigFile)) throw new Exception("ConfigFile ainda existe apos DeleteAll");
            });

            // 5. DwmEngine 5x5 Matrix & Math
            Run("DwmEngine: Calculo da Matriz 5x5 e Identidade", delegate {
                float[] m = new float[25];
                DisplaySettings def = new DisplaySettings();
                DwmEngine.BuildMatrix(def, true, m);

                // Verifica diagonal principal (1, 1, 1, 1, 1)
                if (Math.Abs(m[0] - 1.0f) > 0.01f || Math.Abs(m[6] - 1.0f) > 0.01f || Math.Abs(m[12] - 1.0f) > 0.01f) {
                    throw new Exception("Matriz neutra nao possui diagonal correta");
                }

                // Matriz com contraste alterado
                DisplaySettings cSettings = new DisplaySettings();
                cSettings.Contrast = 1.5;
                DwmEngine.BuildMatrix(cSettings, true, m);
                if (Math.Abs(m[0] - 1.5f) > 0.01f) throw new Exception("Diagonal do contraste incorreta: " + m[0]);

                // Mesmo com includeBrightnessAndTemp=false (monitor individual selecionado), Contrast/Gamma/RGB devem continuar ativos no DWM:
                cSettings.Gamma = 1.4;
                cSettings.Red = 0.8;
                cSettings.Green = 0.7;
                cSettings.Blue = 0.6;
                DwmEngine.BuildMatrix(cSettings, false, m);
                if (Math.Abs(m[0] - 1.2f) > 0.01f) throw new Exception("Contrast*Red deve funcionar com monitor individual selecionado: " + m[0]);
                if (Math.Abs(m[6] - 1.05f) > 0.01f) throw new Exception("Contrast*Green deve funcionar com monitor individual selecionado: " + m[6]);
                if (Math.Abs(m[12] - 0.9f) > 0.01f) throw new Exception("Contrast*Blue deve funcionar com monitor individual selecionado: " + m[12]);
                if (Math.Abs(m[20]) < 0.01f) throw new Exception("Offset de Contrast/Gamma deve estar ativo com monitor individual selecionado: " + m[20]);
            });

            // 6. Scheduler Logic Tests
            Run("Scheduler: Logica circadiana de time slots", delegate {
                TimeSpan[] slots = new TimeSpan[] {
                    new TimeSpan(8, 0, 0),   // Day
                    new TimeSpan(18, 30, 0), // Sunset
                    new TimeSpan(22, 0, 0)   // Night
                };

                // 10:00 -> Day (slot 0)
                if (SchedulerLogic.CurrentSlot(new TimeSpan(10, 0, 0), slots) != 0) throw new Exception("10:00 deveria ser Day");
                // 19:00 -> Sunset (slot 1)
                if (SchedulerLogic.CurrentSlot(new TimeSpan(19, 0, 0), slots) != 1) throw new Exception("19:00 deveria ser Sunset");
                // 23:30 -> Night (slot 2)
                if (SchedulerLogic.CurrentSlot(new TimeSpan(23, 30, 0), slots) != 2) throw new Exception("23:30 deveria ser Night");
                // 02:00 -> Night (slot 2, wrapping past midnight)
                if (SchedulerLogic.CurrentSlot(new TimeSpan(2, 0, 0), slots) != 2) throw new Exception("02:00 deveria ser Night");
            });

            // 7. Overlay Requirement
            Run("Overlay: NeedsOverlay condicao sob demanda", delegate {
                DisplaySettings neutral = new DisplaySettings();
                if (ScreenOverlay.NeedsOverlay(neutral)) throw new Exception("Display neutro nao precisa de overlay");

                DisplaySettings dimmed = new DisplaySettings();
                dimmed.Brightness = 0.8;
                if (!ScreenOverlay.NeedsOverlay(dimmed)) throw new Exception("Display com brilho 0.8 precisa de overlay");
            });

            // 8. Brightness 0-1000% Range and Boost
            Run("Brightness: Escala 0 a 1000% com padrao em 100% (1.0) e ganho de matriz", delegate {
                DisplaySettings boost = new DisplaySettings();
                boost.Brightness = 10.0; // 1000%
                float[] m = new float[25];
                DwmEngine.BuildMatrix(boost, true, m);
                if (Math.Abs(m[0] - 10.0f) > 0.01f) throw new Exception("Diagonal do ganho de brilho 1000% incorreta: " + m[0]);

                if (!ScreenOverlay.NeedsOverlay(boost)) throw new Exception("Brilho 1000% deve ativar Overlay para per-monitor");

                // Teste clamp no ProfileManager (suporta ate 10.00 / 1000% sem truncar)
                DisplaySettings pSet = new DisplaySettings();
                pSet.Brightness = 8.50;
                ProfileManager pm = new ProfileManager();
                pm.SaveProfile("BoostTest", pSet);
                ProfileManager pmReloaded = new ProfileManager();
                UserProfile p = pmReloaded.Find("BoostTest");
                if (p == null || Math.Abs(p.Brightness - 8.50) > 0.01) throw new Exception("ProfileManager nao preservou brilho 850%");

                double parsedB;
                if (!SliderValueParser.TryParseSliderValue("1000%", 0.0, 10.0, 100.0, false, out parsedB) || Math.Abs(parsedB - 10.0) > 0.001) {
                    throw new Exception("SliderValueParser falhou para 1000%");
                }
            });

            // 9. Manual Numeric Entry Parser & DwmEngine.ForceReapply
            Run("Input: SliderValueParser (% / K / virgula / clamp) e ForceReapply", delegate {
                double v;
                if (!SliderValueParser.TryParseSliderValue("145%", 0.0, 2.0, 100.0, false, out v) || Math.Abs(v - 1.45) > 0.001)
                    throw new Exception("Falha ao interpretar '145%'");

                if (!SliderValueParser.TryParseSliderValue("1,25", 0.6, 2.0, 1.0, true, out v) || Math.Abs(v - 1.25) > 0.001)
                    throw new Exception("Falha ao interpretar gamma '1,25'");

                if (!SliderValueParser.TryParseSliderValue("4800 K", 3000, 9000, 1.0, false, out v) || Math.Abs(v - 4800) > 0.01)
                    throw new Exception("Falha ao interpretar '4800 K'");

                if (!SliderValueParser.TryParseSliderValue("999", 0.0, 2.0, 100.0, false, out v) || Math.Abs(v - 2.0) > 0.001)
                    throw new Exception("Falha no clamp maximo (999 -> 2.0)");

                if (!SliderValueParser.TryParseSliderValue("-10", 0.5, 1.5, 100.0, false, out v) || Math.Abs(v - 0.5) > 0.001)
                    throw new Exception("Falha no clamp minimo (-10 -> 0.5)");

                if (SliderValueParser.TryParseSliderValue("abc", 0.0, 2.0, 100.0, false, out v))
                    throw new Exception("Texto invalido nao deveria ser aceito");

                DwmEngine.ForceReapply();
            });

            // 10. Color Vibrance Matrix & Profile Persistence
            Run("Vibrance: Matriz Rec.709 (0% P&B, 100% neutro, 160% vibrante) e persistencia", delegate {
                DisplaySettings mono = new DisplaySettings();
                mono.Vibrance = 0.0;
                float[] m = new float[25];
                DwmEngine.BuildMatrix(mono, true, true, m);
                if (Math.Abs(m[0] - 0.2126f) > 0.001f || Math.Abs(m[5] - 0.7152f) > 0.001f || Math.Abs(m[10] - 0.0722f) > 0.001f)
                    throw new Exception("Vibrance 0% deveria produzir luminancia Rec.709");

                DisplaySettings vivid = new DisplaySettings();
                vivid.Brightness = 0.5;
                vivid.Vibrance = 1.6;
                // Modo vibrance-only (quando Hardware LUT cuida de brilho/contraste/gama):
                DwmEngine.BuildMatrix(vivid, false, true, m);
                double graySum = m[0] + m[5] + m[10];
                if (Math.Abs(graySum - 1.0) > 0.001) throw new Exception("Soma da coluna para cinza neutro deve ser 1.0: " + graySum);
                if (m[0] <= 1.0f || m[5] >= 0.0f) throw new Exception("Vibrance 160% deve aumentar canal primario e reduzir acoplamento cruzado");

                ProfileManager pm = new ProfileManager();
                pm.SaveProfile("VividTest", vivid);
                ProfileManager pmReload = new ProfileManager();
                UserProfile loaded = pmReload.Find("VividTest");
                if (loaded == null || Math.Abs(loaded.Vibrance - 1.6) > 0.01) throw new Exception("ProfileManager nao persistiu Vibrance");
            });

            // 11. HardwareLutEngine Ramp & Config Flag
            Run("HardwareLUT: Geracao da curva 16-bit e persistencia de UseHardwareLut", delegate {
                DisplaySettings ds = new DisplaySettings();
                ds.Gamma = 1.4;
                ds.Brightness = 1.2;
                ushort[] ramp = new ushort[768];
                HardwareLutEngine.BuildRamp(ds, ramp);
                if (ramp[0] != 0 || ramp[255] != 65535) throw new Exception("Extremos da rampa LUT invalidos");
                if (ramp[128] <= 32768) throw new Exception("Gamma 1.4 + brilho 120% deve elevar meios-tons na rampa LUT");

                AppConfig cfg = new AppConfig();
                cfg.UseHardwareLut = true;
                cfg.Save();
                AppConfig cfg2 = AppConfig.Load();
                if (!cfg2.UseHardwareLut) throw new Exception("AppConfig nao persistiu UseHardwareLut");
            });

            // 12. Admin Elevation Helper & Config Persistence
            Run("Admin: Verificacao de privilegio e persistencia de RunAsAdmin", delegate {
                bool elevated = AdminHelper.IsElevated();
                if (elevated != true && elevated != false) throw new Exception("Retorno invalido");

                AppConfig cfg = new AppConfig();
                cfg.RunAsAdmin = true;
                cfg.Save();
                AppConfig reloaded = AppConfig.Load();
                if (!reloaded.RunAsAdmin) throw new Exception("AppConfig nao persistiu RunAsAdmin");
            });

            // 13. I18n Help & Version 0.2.0 Localization Completeness
            Run("I18n: Help documentation keys and v0.2.0 localized across all 7 languages", delegate {
                AppLanguage origLang = I18n.CurrentLanguage;
                try {
                    string[] keysToCheck = new string[] {
                        "NavHelp", "Vibrance", "AboutVersion",
                        "RunAsAdminTitle", "VideoEngineValueLut",
                        "SchedStatusActive", "SchedStatusInactive",
                        "AutoRevertTitle", "AutoRevertDesc", "AutoRevertSecondsLabel",
                        "HelpTitle", "HelpSubtitle",
                        "HelpMonitorsTitle", "HelpMonitorsBody",
                        "HelpSlidersTitle", "HelpSlidersBody",
                        "HelpPrecisionTitle", "HelpPrecisionBody",
                        "HelpProfilesTitle", "HelpProfilesBody",
                        "HelpSchedulerTitle", "HelpSchedulerBody",
                        "HelpEnginesTitle", "HelpEnginesBody",
                        "HelpSystemTitle", "HelpSystemBody"
                    };
                    foreach (AppLanguage lang in Enum.GetValues(typeof(AppLanguage))) {
                        I18n.CurrentLanguage = lang;
                        for (int k = 0; k < keysToCheck.Length; k++) {
                            string key = keysToCheck[k];
                            string val = I18n.T(key);
                            if (string.IsNullOrEmpty(val) || val == key) {
                                throw new Exception("Missing translation for " + key + " in " + lang);
                            }
                        }
                        if (!I18n.T("AboutVersion").Contains("0.2.0")) {
                            throw new Exception("AboutVersion does not contain 0.2.0 in " + lang);
                        }
                    }
                } finally {
                    I18n.CurrentLanguage = origLang;
                }
            });

            // 14. Auto-Revert Countdown Tracker & Config Persistence
            Run("AutoRevert: Snapshot multi-operacao, reset do contador, expiracao e persistencia", delegate {
                // Default config values
                AppConfig defCfg = new AppConfig();
                if (!defCfg.AutoRevertEnabled || defCfg.AutoRevertSeconds != 15) {
                    throw new Exception("Valores padrao de AutoRevert invalidos");
                }
                defCfg.AutoRevertEnabled = false;
                defCfg.AutoRevertSeconds = 45;
                defCfg.Save();
                AppConfig reloaded = AppConfig.Load();
                if (reloaded.AutoRevertEnabled || reloaded.AutoRevertSeconds != 45) {
                    throw new Exception("AppConfig nao persistiu AutoRevertEnabled/AutoRevertSeconds");
                }

                // Clamp
                if (DisplayRevertTracker.ClampSeconds(1) != DisplayRevertTracker.MinSeconds ||
                    DisplayRevertTracker.ClampSeconds(999) != DisplayRevertTracker.MaxSeconds) {
                    throw new Exception("ClampSeconds fora do limite esperado");
                }

                // Snapshot + reset timer on subsequent edits keeps original snapshot
                DisplaySettings origGlobal = new DisplaySettings();
                origGlobal.Brightness = 1.0;
                origGlobal.Contrast = 1.0;
                Dictionary<string, DisplaySettings> origMap = new Dictionary<string, DisplaySettings>();
                origMap["\\\\.\\DISPLAY1"] = origGlobal.Clone();

                DisplayRevertTracker tracker = new DisplayRevertTracker();
                tracker.BeginOrReset(15, new DisplaySnapshot(origGlobal, origMap, "Standard", false, false, false));
                if (!tracker.IsPending || tracker.SecondsRemaining != 15) {
                    throw new Exception("Contador deveria iniciar em 15");
                }

                // Mutate originals externally to confirm deep clone isolation
                origGlobal.Brightness = 0.5;
                origMap["\\\\.\\DISPLAY1"].Contrast = 1.4;

                // Tick 5 times -> 10s left
                for (int i = 0; i < 5; i++) {
                    if (tracker.Tick()) throw new Exception("Nao deveria expirar antes de 15s");
                }
                if (tracker.SecondsRemaining != 10) throw new Exception("Esperado 10s restantes, obteve " + tracker.SecondsRemaining);

                // Second edit resets countdown back to 15s without replacing the original snapshot
                DisplaySettings midGlobal = new DisplaySettings();
                midGlobal.Brightness = 0.5;
                Dictionary<string, DisplaySettings> midMap = new Dictionary<string, DisplaySettings>();
                midMap["\\\\.\\DISPLAY1"] = midGlobal.Clone();
                tracker.BeginOrReset(15, new DisplaySnapshot(midGlobal, midMap, "Warm", false, true, true));
                if (tracker.SecondsRemaining != 15) throw new Exception("Segunda modificacao deveria resetar contador para 15s");

                // Tick 14 times -> 1s left (still not expired)
                for (int i = 0; i < 14; i++) {
                    if (tracker.Tick()) throw new Exception("Expirou cedo demais no tick " + i);
                }
                if (tracker.SecondsRemaining != 1) throw new Exception("Esperado 1s restante");

                // Final tick expires -> original snapshot restored
                if (!tracker.Tick()) throw new Exception("Deveria expirar no 15o segundo");
                if (tracker.IsPending) throw new Exception("IsPending deveria ser false apos expirar");
                DisplaySnapshot snap = tracker.TakeSnapshotAndClear();
                if (snap == null || Math.Abs(snap.GlobalSettings.Brightness - 1.0) > 0.001 ||
                    Math.Abs(snap.PerMonitor["\\\\.\\DISPLAY1"].Contrast - 1.0) > 0.001 ||
                    snap.ActiveProfileName != "Standard" || snap.SyncAllMonitors) {
                    throw new Exception("Snapshot revertido nao preservou o estado original antes da primeira alteracao");
                }

                // Commit clears pending without expiring
                tracker.BeginOrReset(15, new DisplaySnapshot(midGlobal, midMap, "Warm", false, true, false));
                tracker.Commit();
                if (tracker.IsPending || tracker.SecondsRemaining != 0 || tracker.Tick()) {
                    throw new Exception("Commit deveria cancelar o contador imediatamente");
                }
            });

            // Limpa diretorio temporario de testes
            AppPaths.DataDirOverride = null;
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }

            Console.WriteLine();
            Console.WriteLine("-------------------------------------------------");
            Console.WriteLine(string.Format("Resultado: {0} passaram, {1} falharam.", passed, failed));
            Console.WriteLine("=================================================");

            return failed == 0 ? 0 : 1;
        }
    }
}
