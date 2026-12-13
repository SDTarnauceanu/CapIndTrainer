using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Mafi;
using Mafi.Base;
using Mafi.Collections;
using Mafi.Core;
using Mafi.Core.Economy;
using Mafi.Core.Mods;
using Mafi.Core.Prototypes;
using Mafi.Core.Products;
using Mafi.Core.Population;
using Mafi.Core.Research;
using Mafi.Unity.InputControl;
using Mafi.Unity;
using UnityEngine;

namespace QuickResearchTrainer {

	public sealed class QuickResearchTrainerMod : DataOnlyMod, IMod {
		public QuickResearchTrainerMod(ModManifest manifest) : base(manifest) {
                        Log.Info("Quick Research Trainer loaded. Shortcuts: CTRL + ALT + F12 (research), CTRL + ALT + F11 (add 100 to stocked products).");
		}

		public override void RegisterPrototypes(ProtoRegistrator registrator) {
		}

                private const string SupportedGameBuild = "0.8.8d (Steam build 26535502)";
                private const string SupportedCoreHash = "A914C3BCBE833B68A34B1FA036D1435709E02E0CE8672E5126B795C6178D6A51";

                private static bool IsSupportedGameBuild() {
                        try {
                                using (FileStream assembly = File.OpenRead(typeof(ResearchManager).Assembly.Location))
                                using (var sha256 = System.Security.Cryptography.SHA256.Create()) {
                                        string hash = BitConverter.ToString(sha256.ComputeHash(assembly)).Replace("-", "");
                                        return string.Equals(hash, SupportedCoreHash, StringComparison.Ordinal);
                                }
                        } catch (IOException) {
                                return false;
                        } catch (UnauthorizedAccessException) {
                                return false;
                        }
                }

                public new void Initialize(DependencyResolver resolver, bool gameWasLoaded) {
                        if (!IsSupportedGameBuild()) {
                                Log.Error("Quick Research Trainer requires Captain of Industry " + SupportedGameBuild + ".");
                                return;
                        }
                        var shortcut = new ResearchShortcut(this, resolver.Resolve<IShortcutsRegistry>(), resolver.Resolve<IUnityInputMgr>(), resolver.Resolve<SandboxManager>(), resolver.Resolve<ResearchManager>(), resolver.Resolve<IAssetTransactionManager>(), resolver.Resolve<ProtosDb>());
                        shortcut.ExportProducts();
                        Application.runInBackground = true;
                        var receiver = new GameObject("QuickResearchTrainerReceiver").AddComponent<ResourceRequestReceiver>();
                        receiver.ProcessRequest = shortcut.AddSelectedProduct;
                        var unityManager = resolver.Resolve<UpointsManager>();
                        ProductProto unity = (ProductProto)typeof(UpointsManager).GetField("UnityProto", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(unityManager);
                        receiver.FreezeUnity = () => shortcut.HoldUnity(unity);
                }

		public override void MigrateJsonConfig(VersionSlim savedVersion, Dict<string, object> savedValues) {
		}
	}

	public sealed class ResearchShortcut {
		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
		private readonly SandboxManager m_sandbox;
		private readonly ResearchManager m_research;
                private readonly IAssetTransactionManager m_assets;
                private readonly ProtosDb m_protosDb;

		private static readonly KbHandle FinishResearch = KbHandleBuilder
			.Start("QuickResearchTrainer.FinishCurrentResearch", "Finish current research")
			.SetPrimary(KbModifiers.Ctrl | KbModifiers.Alt, KeyCode.F12)
			.Build();

                private static readonly KbHandle AddStock = KbHandleBuilder
                        .Start("QuickResearchTrainer.AddStock", "Add 100 to each stocked product")
                        .SetPrimary(KbModifiers.Ctrl | KbModifiers.Alt, KeyCode.F11)
                        .Build();

                private static readonly KbHandle AddSelected = KbHandleBuilder
                        .Start("QuickResearchTrainer.AddSelected", "Add selected resource")
                        .SetPrimary(KbModifiers.Ctrl | KbModifiers.Alt, KeyCode.F10)
                        .Build();

		public ResearchShortcut(
			QuickResearchTrainerMod mod,
			IShortcutsRegistry shortcutsRegistry,
			IUnityInputMgr inputManager,
			SandboxManager sandbox,
                        ResearchManager research,
                        IAssetTransactionManager assets,
                        ProtosDb protosDb) {
			m_sandbox = sandbox;
			m_research = research;
                        m_assets = assets;
                        m_protosDb = protosDb;
			shortcutsRegistry.Add(mod, FinishResearch);
			inputManager.RegisterGlobalShortcut(FinishResearch, FinishCurrentResearch);
                        shortcutsRegistry.Add(mod, AddStock);
                        inputManager.RegisterGlobalShortcut(AddStock, Add100ToStockedProducts);
                        shortcutsRegistry.Add(mod, AddSelected);
                        inputManager.RegisterGlobalShortcut(AddSelected, AddSelectedProduct);
		}

                private static string ExchangeDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Captain of Industry", "QuickResearchTrainer");

                public void ExportProducts() {
                        Directory.CreateDirectory(ExchangeDir);
                        File.WriteAllLines(Path.Combine(ExchangeDir, "products.txt"), m_protosDb.All<ProductProto>().Select(p => p.Id.ToString()).OrderBy(x => x).ToArray());
                        Log.Info("Quick Research Trainer: resource list exported; shortcuts registered.");
                }

                public void HoldUnity(ProductProto unity) {
                        string config = Path.Combine(ExchangeDir, "freeze-unity.txt");
                        if (!File.Exists(config)) return;
                        try {
                                int target;
                                if (!int.TryParse(File.ReadAllText(config), out target) || target < 0 || target > 1000000) return;
                                int desiredQuantity = new Upoints(target).GetQuantityRounded().Value;
                                int current = (int)m_assets.GetAvailableQuantityForRemoval(unity).Value;
                                if (current < desiredQuantity) m_assets.StoreValue(unity.Id.ToAssetValue(desiredQuantity - current, m_protosDb), CreateReason.Cheated);
                                else if (current > desiredQuantity) m_assets.RemoveAsMuchAs(new ProductQuantity(unity, new Quantity(current - desiredQuantity)), DestroyReason.Cheated);
                                File.WriteAllText(Path.Combine(ExchangeDir, "unity-status.txt"), "Unity held at " + target + ".");
                        } catch (Exception ex) {
                                File.WriteAllText(Path.Combine(ExchangeDir, "unity-status.txt"), "Unity freeze failed: " + ex.Message);
                        }
                }

                public bool AddSelectedProduct() {
                        string request = Path.Combine(ExchangeDir, "request.txt");
                        string result = Path.Combine(ExchangeDir, "result.txt");
                        try {
                                if (!File.Exists(request)) return true;
                                string[] parts = File.ReadAllLines(request);
                                File.Delete(request);
                                if (parts.Length != 3) throw new Exception("Invalid resource request.");
                                int amount;
                                if (!int.TryParse(parts[2], out amount) || amount < 1 || amount > 1000000) throw new Exception("Amount must be 1 to 1,000,000.");
                                ProductProto product = m_protosDb.All<ProductProto>().FirstOrDefault(p => p.Id.ToString() == parts[1]);
                                if (product == null) throw new Exception("Resource not found in this save.");
                                m_assets.StoreValue(product.Id.ToAssetValue(amount, m_protosDb), CreateReason.Cheated);
                                File.WriteAllText(result, parts[0] + "\nAdded " + amount + " of " + parts[1] + ".");
                        } catch (Exception ex) {
                                File.WriteAllText(result, "ERROR\n" + ex.Message);
                                Log.Error("Quick Research Trainer: " + ex);
                        }
                        return true;
                }

		private bool FinishCurrentResearch() {
			try {
				if (!m_sandbox.CanCheat) {
					InvokeFirstAvailable(m_sandbox, "EnableSandboxMode", "enableSandbox");
				}

				InvokeRequired(m_research, "Cheat_FinishCurrent");
				Log.Info("Quick Research Trainer: current research finished.");
			} catch (Exception ex) {
				Log.Error("Quick Research Trainer could not finish current research: " + ex);
			}

			return true;
		}

                private bool Add100ToStockedProducts() {
                        try {
                                int changed = 0;
                                foreach (ProductProto product in m_protosDb.All<ProductProto>()) {
                                        long available = m_assets.GetAvailableQuantityForRemoval(product).Value;
                                        if (available <= 0) {
                                                continue;
                                        }
                                        m_assets.StoreValue(product.Id.ToAssetValue(100, m_protosDb), CreateReason.Cheated);
                                        changed++;
                                }
                                Log.Info("Quick Research Trainer: added 100 units to " + changed + " product types that already had stock.");
                        } catch (Exception ex) {
                                Log.Error("Quick Research Trainer could not add stock: " + ex);
                        }

                        return true;
                }

		private static void InvokeRequired(object target, string methodName) {
			MethodInfo method = target.GetType().GetMethod(methodName, PrivateInstance);
			if (method == null) {
				throw new MissingMethodException(target.GetType().FullName, methodName);
			}

			method.Invoke(target, null);
		}

		private static void InvokeFirstAvailable(object target, params string[] methodNames) {
			foreach (string methodName in methodNames) {
				MethodInfo method = target.GetType().GetMethod(
					methodName,
					BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (method != null) {
					method.Invoke(target, null);
					return;
				}
			}

			throw new MissingMethodException(target.GetType().FullName, string.Join(" or ", methodNames));
		}
	}

        public sealed class ResourceRequestReceiver : MonoBehaviour {
                public Func<bool> ProcessRequest;
                public Action FreezeUnity;
                private float m_nextPoll;
                private void Update() {
                        if (Time.realtimeSinceStartup < m_nextPoll) return;
                        m_nextPoll = Time.realtimeSinceStartup + 0.25f;
                        if (ProcessRequest != null) ProcessRequest();
                        if (FreezeUnity != null) FreezeUnity();
                }
        }
}
