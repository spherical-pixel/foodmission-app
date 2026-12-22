using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using Unity.AppUI.Navigation;
using Unity.AppUI.Navigation.Generated;
using UnityEngine;
using UnityEngine.TestTools;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class FoodFactsViewModelTests
    {
        private Mock<IFoodFactService> _mockFoodFactService;
        private Mock<IDimensionService> _mockDimensionService;
        private TestStoreService _storeService;
        private FoodFactsViewModel _vm;
        private Func<bool> _originalOverride;
        private bool _originalDevUnlocks;

        private Dimension[] _mockDimensions;
        private FoodFact[] _mockFacts;

        [SetUp]
        public void SetUp()
        {
            _originalOverride = FoodProductFlow.UseDirectClientOverride;
            _originalDevUnlocks = DevUnlocks.All;
            DevUnlocks.All = false;
            FoodProductFlow.UseDirectClientOverride = () => false;

            _mockFoodFactService = new Mock<IFoodFactService>();
            _mockDimensionService = new Mock<IDimensionService>();
            _storeService = new TestStoreService();
            _storeService.SetAppState(new AppState
            {
                accessToken = "test-token",
                tokenType = "Bearer",
                lang = "es"
            });

            _mockDimensions = new[]
            {
                new Dimension
                {
                    id = "dim-1",
                    code = "DIET_CHANGES",
                    name = "Cambios en la dieta",
                    sortOrder = 1,
                    topics = new[]
                    {
                        new Topic { id = "top-1", code = "REDUCING_MEAT_CONSUMPTION", name = "Reducción de carne", dimensionId = "dim-1", sortOrder = 1 },
                        new Topic { id = "top-2", code = "ALTERNATIVE_STAPLE_FOODS", name = "Alimentos básicos alternativos", dimensionId = "dim-1", sortOrder = 2 }
                    }
                },
                new Dimension
                {
                    id = "dim-2",
                    code = "FOOD_WASTE",
                    name = "Desperdicio de comida",
                    sortOrder = 2,
                    topics = new[]
                    {
                        new Topic { id = "top-3", code = "PLATE_WASTE", name = "Restos del plato", dimensionId = "dim-2", sortOrder = 1 }
                    }
                }
            };

            _mockFacts = new[]
            {
                new FoodFact
                {
                    id = "f-1",
                    code = "FF1.1.2",
                    topicId = "top-1",
                    body = "Segundo dato sobre carne",
                    level = FoodFactLevel.Beginner
                },
                new FoodFact
                {
                    id = "f-2",
                    code = "FF1.1.1",
                    topicId = "top-1",
                    body = "Primer dato sobre carne",
                    level = FoodFactLevel.Intermediate
                },
                new FoodFact
                {
                    id = "f-3",
                    code = "FF1.2.1",
                    topicId = "top-2",
                    body = "Dato staples",
                    level = FoodFactLevel.Advanced
                },
                new FoodFact
                {
                    id = "f-4",
                    code = "FF5.1.1",
                    topicId = "top-3",
                    body = "Dato desperdicio",
                    level = FoodFactLevel.Beginner
                }
            };

            _mockDimensionService.Setup(d => d.IsLoaded).Returns(true);
            _mockDimensionService.Setup(d => d.GetAllDimensions()).Returns(_mockDimensions);
            _mockDimensionService.Setup(d => d.GetTopicsForDimension("DIET_CHANGES")).Returns(_mockDimensions[0].topics);
            _mockDimensionService.Setup(d => d.GetTopicsForDimension("FOOD_WASTE")).Returns(_mockDimensions[1].topics);

            _mockFoodFactService.Setup(s => s.GetUserProgressListAsync())
                .ReturnsAsync((Array.Empty<FoodFactProgressResponse>(), null));

            _vm = new FoodFactsViewModel(
                _storeService,
                _mockFoodFactService.Object,
                _mockDimensionService.Object
            );
        }

        [TearDown]
        public void TearDown()
        {
            FoodProductFlow.UseDirectClientOverride = _originalOverride;
            DevUnlocks.All = _originalDevUnlocks;
            _vm?.Dispose();
        }

        [Test]
        public void InitialState_ShouldHaveDefaultValues()
        {
            Assert.IsFalse(_vm.IsLoading);
            Assert.AreEqual(FoodFactFilterLevel.All, _vm.SelectedLevel);
            Assert.AreEqual(FoodFactFilterStatus.All, _vm.SelectedStatus);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.IsNull(_vm.ErrorDetail);
            Assert.IsEmpty(_vm.DisplayGroups);
            Assert.AreEqual(0, _vm.TotalFactsCount);
        }

        [Test]
        public async Task LoadDataAsync_WhenSuccessful_BuildsHierarchicalDisplayGroups()
        {
            _mockFoodFactService.Setup(s => s.GetFoodFactsAsync(null, 1, 200, null))
                .ReturnsAsync((new PaginatedFoodFactResponse
                {
                    data = _mockFacts,
                    meta = new PaginationMeta { total = 4 }
                }, null));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNull(_vm.ErrorMessage);
            Assert.AreEqual(4, _vm.TotalFactsCount);
            Assert.AreEqual(2, _vm.DisplayGroups.Count);

            // Dimension 1
            var dim1Group = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsNotNull(dim1Group);
            Assert.AreEqual(1, dim1Group.TotalCount, "only the user's level");
            Assert.AreEqual(2, dim1Group.Topics.Count);

            // Topic 1 sorting check (FF1.1.1 should precede FF1.1.2)
            var top1 = dim1Group.Topics.FirstOrDefault(t => t.Topic.code == "REDUCING_MEAT_CONSUMPTION");
            Assert.IsNotNull(top1);
            Assert.AreEqual(2, top1.Facts.Count);
            Assert.AreEqual("FF1.1.1", top1.Facts[0].FoodFact.code);
            Assert.AreEqual("FF1.1.2", top1.Facts[1].FoodFact.code);
        }

        [Test]
        public async Task LoadDataAsync_WhenServiceReturnsError_SetsErrorDetail()
        {
            _mockFoodFactService.Setup(s => s.GetFoodFactsAsync(null, 1, 200, null))
                .ReturnsAsync((null, new ApiErrorResponse { message = "Unauthorized access", statusCode = 401 }));

            await _vm.LoadDataAsync();

            Assert.IsFalse(_vm.IsLoading);
            Assert.IsNotNull(_vm.ErrorDetail);
            Assert.AreEqual("Unauthorized access", _vm.ErrorMessage);
            Assert.IsEmpty(_vm.DisplayGroups);
        }

        [Test]
        public void SetLevelFilter_ShouldFilterDisplayGroupsCorrectly()
        {
            _vm.SetRawDataForTesting(_mockFacts);

            // Filter Beginner
            _vm.SetLevelFilter(FoodFactLevel.Beginner);
            Assert.AreEqual(FoodFactLevel.Beginner, _vm.SelectedLevel);
            Assert.AreEqual(2, _vm.TotalFactsCount);

            // Filter Intermediate
            _vm.SetLevelFilter(FoodFactLevel.Intermediate);
            Assert.AreEqual(FoodFactLevel.Intermediate, _vm.SelectedLevel);
            Assert.AreEqual(1, _vm.TotalFactsCount);

            // Filter All
            _vm.SetLevelFilter(FoodFactFilterLevel.All);
            Assert.AreEqual(4, _vm.TotalFactsCount);
        }

        [Test]
        public void ToggleDimensionExpanded_ShouldToggleState()
        {
            _vm.SetRawDataForTesting(_mockFacts);

            var dim1Group = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsNotNull(dim1Group);
            Assert.IsFalse(dim1Group.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsTrue(dim1Group.IsExpanded);

            _vm.ToggleDimensionExpanded("DIET_CHANGES");
            Assert.IsFalse(dim1Group.IsExpanded);
        }

        [Test]
        public void OpenFoodFact_ShouldRaiseNavigationRequested_WithCorrectArguments()
        {
            string requestedAction = null;
            Argument[] requestedArgs = null;

            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            var fact = _mockFacts[0];
            _vm.OpenFoodFact(fact);

            Assert.AreEqual(Actions.open_food_fact, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual("code", requestedArgs[0].name);
            Assert.AreEqual(fact.code, requestedArgs[0].value);
            Assert.AreEqual("id", requestedArgs[1].name);
            Assert.AreEqual(fact.id, requestedArgs[1].value);
        }

        [Test]
        public void OpenRandomFact_ShouldSelectFactFromPool()
        {
            string requestedAction = null;
            Argument[] requestedArgs = null;

            _vm.NavigationRequested += (action, args) =>
            {
                requestedAction = action;
                requestedArgs = args;
            };

            _vm.SetRawDataForTesting(_mockFacts);
            _vm.SetLevelFilter(FoodFactLevel.Intermediate); // only f-2 (FF1.1.1)

            _vm.OpenRandomFact();

            Assert.AreEqual(Actions.open_food_fact, requestedAction);
            Assert.IsNotNull(requestedArgs);
            Assert.AreEqual("FF1.1.1", requestedArgs[0].value);
        }

        [Test]
        public async Task LoadDataAsync_WithUserProgress_SetsCompletionStatusAndCompletedCount()
        {
            _mockFoodFactService.Setup(s => s.GetFoodFactsAsync(null, 1, 200, null))
                .ReturnsAsync((new PaginatedFoodFactResponse
                {
                    data = _mockFacts,
                    meta = new PaginationMeta { total = 4 }
                }, null));

            var userProgress = new[]
            {
                new FoodFactProgressResponse
                {
                    foodFactCode = "FF1.1.1",
                    readAt = "2026-09-17T10:00:00Z"
                },
                new FoodFactProgressResponse
                {
                    foodFactCode = "FF5.1.1",
                    readAt = "2026-09-17T10:00:00Z"
                }
            };

            _mockFoodFactService.Setup(s => s.GetUserProgressListAsync())
                .ReturnsAsync((userProgress, null));

            await _vm.LoadDataAsync();

            Assert.AreEqual(4, _vm.TotalFactsCount);
            Assert.AreEqual(2, _vm.CompletedFactsCount);

            var dim1Group = _vm.DisplayGroups.FirstOrDefault(g => g.Dimension.code == "DIET_CHANGES");
            Assert.IsNotNull(dim1Group);
            Assert.AreEqual(0, dim1Group.CompletedCount, "the fact read is of another level");
            Assert.AreEqual(1, dim1Group.TotalCount, "only the user's level");

            var top1 = dim1Group.Topics.FirstOrDefault(t => t.Topic.code == "REDUCING_MEAT_CONSUMPTION");
            Assert.IsNotNull(top1);
            Assert.IsTrue(top1.Facts.First(f => f.FoodFact.code == "FF1.1.1").IsCompleted);
            Assert.IsFalse(top1.Facts.First(f => f.FoodFact.code == "FF1.1.2").IsCompleted);
        }

        [Test]
        public void OpenRandomFact_WhenSomeFactsCompleted_PrioritizesPendingFacts()
        {
            string requestedCode = null;
            _vm.NavigationRequested += (action, args) =>
            {
                if (action == Actions.open_food_fact)
                {
                    requestedCode = args.FirstOrDefault(a => a.name == "code")?.value;
                }
            };

            // Two beginner facts: FF1.1.2 and FF5.1.1
            // Mark FF1.1.2 as read
            var progress = new[]
            {
                new FoodFactProgressResponse { foodFactCode = "FF1.1.2" }
            };

            _vm.SetRawDataForTesting(_mockFacts, progress);
            _vm.SetLevelFilter(FoodFactLevel.Beginner);

            _vm.OpenRandomFact();

            // Should select unread beginner fact (FF5.1.1)
            Assert.AreEqual("FF5.1.1", requestedCode);
        }

        [Test]
        public void SetStatusFilter_FiltersFoodFactsByCompletion()
        {
            var progress = new[]
            {
                new FoodFactProgressResponse { foodFactCode = "FF1.1.1" },
                new FoodFactProgressResponse { foodFactCode = "FF5.1.1" }
            };

            _vm.SetRawDataForTesting(_mockFacts, progress);
            Assert.AreEqual(4, _vm.TotalFactsCount);
            Assert.AreEqual(2, _vm.CompletedFactsCount);

            // Filter Completed (Read)
            _vm.SetStatusFilter(FoodFactFilterStatus.Completed);
            Assert.AreEqual(FoodFactFilterStatus.Completed, _vm.SelectedStatus);

            var completedFacts = _vm.DisplayGroups
                .SelectMany(g => g.Topics)
                .SelectMany(t => t.Facts)
                .ToList();
            Assert.AreEqual(2, completedFacts.Count);
            Assert.IsTrue(completedFacts.All(f => f.IsCompleted));

            // Filter Pending (Unread)
            _vm.SetStatusFilter(FoodFactFilterStatus.Pending);
            Assert.AreEqual(FoodFactFilterStatus.Pending, _vm.SelectedStatus);

            var pendingFacts = _vm.DisplayGroups
                .SelectMany(g => g.Topics)
                .SelectMany(t => t.Facts)
                .ToList();
            Assert.AreEqual(2, pendingFacts.Count);
            Assert.IsTrue(pendingFacts.All(f => !f.IsCompleted));

            // Filter All
            _vm.SetStatusFilter(FoodFactFilterStatus.All);
            var allFacts = _vm.DisplayGroups
                .SelectMany(g => g.Topics)
                .SelectMany(t => t.Facts)
                .ToList();
            Assert.AreEqual(4, allFacts.Count);
        }

        [Test]
        public void SetStatusFilter_CombinedWithLevelFilter_FiltersCorrectly()
        {
            var progress = new[]
            {
                new FoodFactProgressResponse { foodFactCode = "FF1.1.2" } // Beginner fact
            };

            _vm.SetRawDataForTesting(_mockFacts, progress);

            // Level: Beginner (FF1.1.2 and FF5.1.1), Status: Completed -> only FF1.1.2
            _vm.SetLevelFilter(FoodFactLevel.Beginner);
            _vm.SetStatusFilter(FoodFactFilterStatus.Completed);

            var facts = _vm.DisplayGroups
                .SelectMany(g => g.Topics)
                .SelectMany(t => t.Facts)
                .ToList();
            Assert.AreEqual(1, facts.Count);
            Assert.AreEqual("FF1.1.2", facts[0].FoodFact.code);
            Assert.IsTrue(facts[0].IsCompleted);

            // Level: Beginner, Status: Pending -> only FF5.1.1
            _vm.SetStatusFilter(FoodFactFilterStatus.Pending);
            facts = _vm.DisplayGroups
                .SelectMany(g => g.Topics)
                .SelectMany(t => t.Facts)
                .ToList();
            Assert.AreEqual(1, facts.Count);
            Assert.AreEqual("FF5.1.1", facts[0].FoodFact.code);
            Assert.IsFalse(facts[0].IsCompleted);
        }

        [Test]
        public void OpenRandomFact_WhenStatusFilterCompleted_PicksOnlyCompletedFact()
        {
            string requestedCode = null;
            _vm.NavigationRequested += (action, args) =>
            {
                if (action == Actions.open_food_fact)
                {
                    requestedCode = args.FirstOrDefault(a => a.name == "code")?.value;
                }
            };

            var progress = new[]
            {
                new FoodFactProgressResponse { foodFactCode = "FF1.1.2" }
            };

            _vm.SetRawDataForTesting(_mockFacts, progress);
            _vm.SetLevelFilter(FoodFactLevel.Beginner);
            _vm.SetStatusFilter(FoodFactFilterStatus.Completed);

            _vm.OpenRandomFact();

            // Must select the only completed beginner fact
            Assert.AreEqual("FF1.1.2", requestedCode);
        }

        [Test]
        public void FoodFacts_AboveLevel_AreLockedAndSortedLastInTopic()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(new Dimension { id = "dim-1", code = DimensionCode.DietChanges, name = "Diet" });
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            var facts = new[]
            {
                new FoodFact { id = "a", code = "A", topicId = "top-1", level = "ADVANCED" },
                new FoodFact { id = "b", code = "B", topicId = "top-1", level = "BEGINNER" }
            };

            _vm.SetRawDataForTesting(facts, new FoodFactProgressResponse[0]);

            var items = _vm.DisplayGroups.SelectMany(g => g.Topics).SelectMany(t => t.Facts).ToList();
            Assert.AreEqual("b", items[0].FoodFact.id);
            Assert.IsFalse(items[0].IsLocked);
            Assert.IsTrue(items[1].IsLocked);
            CollectionAssert.AreEqual(new[] { "ADVANCED" }, _vm.DisplayGroups.First().UpperLevels);
        }

        [Test]
        public void RandomFact_NeverPicksLockedFact()
        {
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(new Dimension { id = "dim-1", code = DimensionCode.DietChanges, name = "Diet" });
            _storeService.SetAppState(new AppState { accessToken = "t", lang = "es", userSegment = "BEGINNER" });
            _vm.SetRawDataForTesting(new[]
            {
                new FoodFact { id = "a", code = "A", topicId = "top-1", level = "ADVANCED" },
                new FoodFact { id = "b", code = "B", topicId = "top-1", level = "BEGINNER" }
            }, new FoodFactProgressResponse[0]);
            var opened = new List<string>();
            _vm.NavigationRequested += (a, args) => opened.Add((string)args.First(x => x.name == "id").value);

            for (int i = 0; i < 20; i++)
            {
                _vm.OpenRandomFact();
            }

            Assert.AreEqual(20, opened.Count);
            CollectionAssert.DoesNotContain(opened, "a");
        }

        [Test]
        public void DisplayGroups_ShowTheUserLevelOfEachDimension()
        {
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                userSegment = "BEGINNER",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Advanced) }
            });

            _vm.SetRawDataForTesting(_mockFacts);

            var diet = _vm.DisplayGroups.First(g => g.Dimension?.code == DimensionCode.DietChanges);
            Assert.AreEqual(ContentLevel.Advanced, diet.UserLevel);
        }

        // ── Previous levels hidden (2026-10-12) ─────────────────

        [Test]
        public void PreviousLevels_HiddenPerDimensionAcrossTopics_ExplicitFilterShowsThem()
        {
            var diet = _mockDimensions[0];
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-1")).Returns(diet);
            _mockDimensionService.Setup(d => d.GetDimensionForTopic("top-2")).Returns(diet);
            _storeService.SetAppState(new AppState
            {
                accessToken = "t",
                lang = "es",
                dimensionLevels = new[] { new DimensionLevelEntry(DimensionCode.DietChanges, ContentLevel.Intermediate) }
            });
            var facts = new[]
            {
                new FoodFact { id = "b-read", code = "FF1.1.1", topicId = "top-1", level = "BEGINNER" },
                new FoodFact { id = "b-new", code = "FF1.2.1", topicId = "top-2", level = "BEGINNER" },
                new FoodFact { id = "i-1", code = "FF1.1.2", topicId = "top-1", level = "INTERMEDIATE" }
            };
            var progress = new[] { new FoodFactProgressResponse { foodFactCode = "FF1.1.1" } };

            _vm.SetRawDataForTesting(facts, progress);

            FoodFactDisplayGroup group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            CollectionAssert.AreEqual(new[] { "i-1" }, group.Topics.SelectMany(t => t.Facts).Select(f => f.FoodFact.id).ToArray());
            Assert.AreEqual(2, group.PreviousLevelsCount);
            Assert.AreEqual(1, group.TotalCount, "only the user's level");
            Assert.AreEqual(0, group.CompletedCount);

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            Assert.AreEqual(3, group.Topics.SelectMany(t => t.Facts).Count());
            Assert.IsTrue(group.ShowsPreviousLevels);

            _vm.TogglePreviousLevels(DimensionCode.DietChanges);
            _vm.SetLevelFilter("BEGINNER");
            group = _vm.DisplayGroups.Single(g => g.Dimension.code == DimensionCode.DietChanges);
            Assert.AreEqual(2, group.Topics.SelectMany(t => t.Facts).Count());
            Assert.AreEqual(0, group.PreviousLevelsCount);
        }
    }
}
