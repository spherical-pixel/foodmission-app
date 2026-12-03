using System;
using System.Threading.Tasks;

using Moq;
using NUnit.Framework;

namespace eu.foodmission.platform.Tests
{
    [TestFixture]
    public class MealLogDayTypesTests
    {
        private static readonly DateTime Day = new DateTime(2026, 12, 2);

        private static MealLog Log(string type, DateTime local, string status = "CONFIRMED") =>
            new MealLog { typeOfMeal = type, timestamp = local.ToUniversalTime().ToString("o"), status = status };

        [Test]
        public void Of_KeepsConfirmedLogsOfTheDay()
        {
            var logs = new[]
            {
                Log("breakfast", Day.AddHours(8)),
                Log("LUNCH", Day.AddHours(14)),
                Log("DINNER", Day.AddDays(-1).AddHours(21)),
                Log("SNACK", Day.AddHours(17), "DRAFT"),
                null,
                new MealLog { typeOfMeal = "SNACK", timestamp = "not a date" },
            };

            var types = MealLogDayTypes.Of(logs, Day);

            CollectionAssert.AreEquivalent(new[] { "BREAKFAST", "LUNCH" }, types);
            Assert.IsTrue(types.Contains("lunch"), "case-insensitive lookup");
        }

        [Test]
        public void Of_NoLogs_IsEmpty()
        {
            Assert.IsEmpty(MealLogDayTypes.Of(null, Day));
        }

        [Test]
        public async Task LoadAsync_AsksForTheDayAndFiltersIt()
        {
            var service = new Mock<IMealLogService>();
            service.Setup(s => s.GetLogsAsync(1, 50, null, It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((new PaginatedMealLogResponse { data = new[] { Log("DINNER", Day.AddHours(20)) } }, (ApiErrorResponse)null));

            var types = await MealLogDayTypes.LoadAsync(service.Object, Day);

            CollectionAssert.AreEquivalent(new[] { "DINNER" }, types);
            service.Verify(s => s.GetLogsAsync(1, 50, null,
                Day.ToUniversalTime().ToString("o"),
                Day.AddDays(1).AddSeconds(-1).ToUniversalTime().ToString("o")), Times.Once);
        }

        [Test]
        public async Task LoadAsync_Error_IsEmpty()
        {
            var service = new Mock<IMealLogService>();
            service.Setup(s => s.GetLogsAsync(1, 50, null, It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(((PaginatedMealLogResponse)null, new ApiErrorResponse { statusCode = 500 }));

            Assert.IsEmpty(await MealLogDayTypes.LoadAsync(service.Object, Day));
            Assert.IsEmpty(await MealLogDayTypes.LoadAsync(null, Day));
        }
    }
}
