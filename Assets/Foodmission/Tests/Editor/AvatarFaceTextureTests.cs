using NUnit.Framework;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class AvatarFaceTextureTests
    {
        private TestStoreService _storeService;
        private string _folder;

        /// <summary>Keeps the face texture away from the real one of the Editor's app, and the prefab load in the test's hands.</summary>
        private sealed class TestAvatarService : AvatarService
        {
            private readonly string _folder;

            public TestAvatarService(IStoreService storeService, string folder) : base(storeService, null)
            {
                _folder = folder;
            }

            public TaskCompletionSource<GameObject> Prefab { get; } = new TaskCompletionSource<GameObject>();
            public int Loads { get; private set; }

            protected override string FaceTextureFolder => _folder;

            protected override Task<GameObject> LoadPrefabAsync()
            {
                Loads++;
                return Prefab.Task;
            }
        }

        [SetUp]
        public void SetUp()
        {
            _storeService = new TestStoreService();
            _folder = Path.Combine(Path.GetTempPath(), "foodmission-avatar-tests-" + System.Guid.NewGuid());
            Directory.CreateDirectory(_folder);
            PlayerPrefs.DeleteKey("AvatarConfig");
            PlayerPrefs.DeleteKey("HasAvatar");
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_folder, true);
            PlayerPrefs.DeleteKey("AvatarConfig");
            PlayerPrefs.DeleteKey("HasAvatar");
        }

        [Test]
        public void GetFaceTexture_ReturnsNull_WhenHasAvatarIsFalse()
        {
            var avatarService = new TestAvatarService(_storeService, _folder);
            Assert.IsFalse(avatarService.HasAvatar);
            Assert.IsNull(avatarService.GetFaceTexture());
        }

        [Test]
        public void ClearFaceTexture_FiresOnFaceTextureChanged()
        {
            var avatarService = new TestAvatarService(_storeService, _folder);
            bool fired = false;
            avatarService.OnFaceTextureChanged += () => fired = true;

            avatarService.ClearFaceTexture();
            Assert.IsTrue(fired);
            Assert.IsNull(avatarService.GetFaceTexture());
        }

        [Test]
        public async Task SaveCurrentConfigAsync_WithHasAvatarFalse_ClearsFaceTexture()
        {
            var avatarService = new TestAvatarService(_storeService, _folder);
            bool eventFired = false;
            avatarService.OnFaceTextureChanged += () => eventFired = true;

            await avatarService.SetHasAvatarAsync(false);

            Assert.IsTrue(eventFired);
            Assert.IsFalse(avatarService.HasAvatar);
            Assert.IsNull(avatarService.GetFaceTexture());
        }

        [Test]
        public async Task InitializeAsync_CalledTwiceWhileLoading_CreatesOneAvatar()
        {
            Assume.That(GameObject.Find("AvatarController"), Is.Null);
            // Awake does not run in EditMode, so applying the look to the real prefab logs an error
            LogAssert.ignoreFailingMessages = true;
            var avatarService = new TestAvatarService(_storeService, _folder);

            Task first = avatarService.InitializeAsync();
            Task second = avatarService.InitializeAsync();
            avatarService.Prefab.SetResult(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Foodmission/prefabs/AvatarController.prefab"));
            await Task.WhenAll(first, second);

            AvatarController[] created = Object.FindObjectsByType<AvatarController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            try
            {
                Assert.AreEqual(1, avatarService.Loads);
                Assert.AreEqual(1, created.Length);
                Assert.IsTrue(avatarService.IsInitialized);
            }
            finally
            {
                foreach (AvatarController controller in created)
                {
                    Object.DestroyImmediate(controller.gameObject);
                }
            }
        }

        [Test]
        public void AvatarConfig_CreateDefault_ReturnsValidDeterministicConfig()
        {
            var config = AvatarConfig.CreateDefault();
            Assert.IsNotNull(config);
            Assert.IsNotNull(config.hair);
            Assert.IsNotNull(config.eyebrows);
            Assert.IsNotNull(config.eyes);
            Assert.IsNotNull(config.nose);
            Assert.IsNotNull(config.mouth);
            Assert.IsNotNull(config.facialHair);
            Assert.IsNotNull(config.skin);
            Assert.IsNotNull(config.tshirt);
            Assert.IsNotNull(config.trousers);
            Assert.IsNotNull(config.shoes);

            Assert.AreEqual(5, config.hair.idPart);
            Assert.AreEqual(5, config.hair.idColor);
            Assert.AreEqual(1, config.skin.idPart);
            Assert.AreEqual(1, config.skin.idColor);
        }

        [Test]
        public void AvatarService_GetDefaultConfig_ReturnsValidDefaultConfig()
        {
            var avatarService = new TestAvatarService(_storeService, _folder);
            var defaultConfig = avatarService.GetDefaultConfig();
            Assert.IsNotNull(defaultConfig);
            Assert.AreEqual(5, defaultConfig.hair.idPart);
        }
    }
}
