using System.Reflection;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

public class TheoryDiscovererTests : AcceptanceTestV3
{
	readonly ITestFrameworkDiscoveryOptions discoveryOptions = TestData.TestFrameworkDiscoveryOptions(preEnumerateTheories: true);

	[Fact]
	public static async ValueTask NoDataAttributes()
	{
		var failures = await RunAsync<ITestFailed>(typeof(NoDataAttributesClass));

		var failure = Assert.Single(failures);
		Assert.Equal(typeof(TestPipelineException).SafeName(), failure.ExceptionTypes.Single());
		Assert.Equal($"No data found for {typeof(NoDataAttributesClass).FullName}.{nameof(NoDataAttributesClass.TheoryMethod)}", failure.Messages.Single());
	}

#pragma warning disable xUnit1003 // Theory methods must have test data

	class NoDataAttributesClass
	{
		[Theory]
		public void TheoryMethod(int _) { }
	}

#pragma warning restore xUnit1003 // Theory methods must have test data

	[Fact]
	public static async ValueTask NullMemberData_ThrowsInvalidOperationException()
	{
		var results = await RunAsync<ITestFailed>(typeof(NullDataClass));

		var failure = Assert.Single(results);
		Assert.Equal(typeof(ArgumentException).SafeName(), failure.ExceptionTypes.Single());
		Assert.Equal($"Member '{nameof(NullDataClass.InitializedInConstructor)}' on '{typeof(NullDataClass).FullName}' returned null when queried for test data", failure.Messages.Single());
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows
#pragma warning disable xUnit1053 // The static member used as theory data must be statically initialized

	class NullDataClass
	{
		public static IEnumerable<object[]>? InitializedInConstructor;

		public NullDataClass()
		{
			InitializedInConstructor = [["1", "2"]];
		}

		[Theory]
		[MemberData(nameof(InitializedInConstructor))]
		public void NullMemberData(string _1, string _2) { }
	}

#pragma warning restore xUnit1053 // The static member used as theory data must be statically initialized
#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public static async ValueTask EmptyTheoryData_Fail(bool preEnumerateTheories)
	{
		var failures = await RunAsync<ITestFailed>(typeof(EmptyTheoryDataClass), preEnumerateTheories);

		var failure = Assert.Single(failures);
		Assert.Equal(typeof(TestPipelineException).SafeName(), failure.ExceptionTypes.Single());
		Assert.Equal($"No data found for {typeof(EmptyTheoryDataClass).FullName}.{nameof(EmptyTheoryDataClass.TheoryMethod)}", failure.Messages.Single());
	}

	class EmptyTheoryDataAttribute : DataAttribute
	{
		public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
			MethodInfo testMethod,
			DisposalTracker disposalTracker) =>
				new([]);

		public override bool SupportsDiscoveryEnumeration() => true;
	}

	class EmptyTheoryDataClass
	{
		[Theory, EmptyTheoryData]
		public void TheoryMethod(int _) { }
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public static async ValueTask EmptyTheoryData_Skip(bool preEnumerateTheories)
	{
		var messages = await RunAsync(typeof(EmptyTheoryDataClass_Skip), preEnumerateTheories);

		var skipped = Assert.Single(messages.OfType<ITestSkipped>());
		Assert.Equal($"No data found for {typeof(EmptyTheoryDataClass_Skip).FullName}.{nameof(EmptyTheoryDataClass_Skip.TheoryMethod)}", skipped.Reason);

		// Ensure the skip is counted as a skip https://github.com/xunit/xunit/issues/3686
		var assemblyFinished = Assert.Single(messages.OfType<ITestAssemblyFinished>());
		Assert.Equal(1, assemblyFinished.TestsTotal);
		Assert.Equal(0, assemblyFinished.TestsFailed);
		Assert.Equal(1, assemblyFinished.TestsSkipped);
		Assert.Equal(0, assemblyFinished.TestsNotRun);
	}

	class EmptyTheoryDataClass_Skip
	{
		[Theory(SkipTestWithoutData = true), EmptyTheoryData]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask DiscoveryOptions_PreEnumerateTheoriesSetToTrue_YieldsTestCasePerDataRow()
	{
		discoveryOptions.SetPreEnumerateTheories(true);
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<MultipleDataClass>(nameof(MultipleDataClass.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Cast<XunitTestCase>().OrderBy(x => x.TestCaseDisplayName),
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClass).FullName}.{nameof(MultipleDataClass.TheoryMethod)}", testCase.TestCaseDisplayName);
				Assert.Equal(string.Empty, testCase.TestLabel);
			},
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClass).FullName}.{nameof(MultipleDataClass.TheoryMethod)} [abc123]", testCase.TestCaseDisplayName);
				Assert.Equal("abc123", testCase.TestLabel);
			},
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClass).FullName}.{nameof(MultipleDataClass.TheoryMethod)}(_: 2600)", testCase.TestCaseDisplayName);
				Assert.Null(testCase.TestLabel);
			}
		);
	}

	[Fact]
	public async ValueTask DiscoveryOptions_PreEnumerateTheoriesSetToFalse_YieldsSingleTestCase()
	{
		discoveryOptions.SetPreEnumerateTheories(false);
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<MultipleDataClass>(nameof(MultipleDataClass.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		var xunitTestCase = Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(MultipleDataClass).FullName}.{nameof(MultipleDataClass.TheoryMethod)}", testCase.TestCaseDisplayName);
		Assert.Null(xunitTestCase.TestLabel);
	}

	class MultipleDataAttribute : DataAttribute
	{
		public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
			MethodInfo testMethod,
			DisposalTracker disposalTracker) =>
				new([
					new TheoryDataRow([42]) { Label = "abc123", Skip = Skip },
					new TheoryDataRow([2112]) { Label = "", Skip = Skip },
					new TheoryDataRow([2600]) { Skip = Skip }
				]);

		public override bool SupportsDiscoveryEnumeration() => true;
	}

	class MultipleDataClass
	{
		[Theory, MultipleData]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask DiscoveryOptions_PreEnumerateTheoriesSetToTrueWithSkipOnData_YieldsSkippedTestCasePerDataRow()
	{
		discoveryOptions.SetPreEnumerateTheories(true);
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<MultipleDataClassSkipped>(nameof(MultipleDataClassSkipped.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.OrderBy(tc => tc.TestCaseDisplayName),
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClassSkipped).FullName}.{nameof(MultipleDataClassSkipped.TheoryMethod)}", testCase.TestCaseDisplayName);
				Assert.Equal("Skip this attribute", testCase.SkipReason);
			},
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClassSkipped).FullName}.{nameof(MultipleDataClassSkipped.TheoryMethod)} [abc123]", testCase.TestCaseDisplayName);
				Assert.Equal("Skip this attribute", testCase.SkipReason);
			},
			testCase =>
			{
				Assert.Equal($"{typeof(MultipleDataClassSkipped).FullName}.{nameof(MultipleDataClassSkipped.TheoryMethod)}(_: 2600)", testCase.TestCaseDisplayName);
				Assert.Equal("Skip this attribute", testCase.SkipReason);
			}
		);
	}

	class MultipleDataClassSkipped
	{
		[Theory, MultipleData(Skip = "Skip this attribute")]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask ThrowingData()
	{
		var spy = SpyMessageSink.Capture();
		TestContextInternal.Current.DiagnosticMessageSink = spy;
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ThrowingDataClass>(nameof(ThrowingDataClass.TheoryWithMisbehavingData));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(ThrowingDataClass).FullName}.{nameof(ThrowingDataClass.TheoryWithMisbehavingData)}", testCase.TestCaseDisplayName);
		var diagnostic = Assert.Single(spy.Messages.OfType<IDiagnosticMessage>());
		Assert.StartsWith($"Exception thrown during theory discovery on '{typeof(ThrowingDataClass).FullName}.{nameof(ThrowingDataClass.TheoryWithMisbehavingData)}'; falling back to single test case.{Environment.NewLine}System.DivideByZeroException: Attempted to divide by zero.", diagnostic.Message);
	}

	class ThrowingDataAttribute : DataAttribute
	{
		public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
			MethodInfo testMethod,
			DisposalTracker disposalTracker) =>
				throw new DivideByZeroException();

		public override bool SupportsDiscoveryEnumeration() => true;
	}

	class ThrowingDataClass
	{
		[Theory, ThrowingData]
		public void TheoryWithMisbehavingData(string _) { }
	}

	[Fact]
	public async ValueTask DataDiscovererReturningNullGeneratesError()
	{
		var spy = SpyMessageSink.Capture();
		TestContextInternal.Current.DiagnosticMessageSink = spy;
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassUnderTest>(nameof(ClassUnderTest.TestMethod));
		var theoryAttribute = (ITheoryAttribute)testMethod.FactAttributes.Single();

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, theoryAttribute);

		var testCase = Assert.Single(testCases);
		var eeTestCase = Assert.IsType<ExecutionErrorTestCase>(testCase);
		Assert.Equal("Test data returned null for TheoryDiscovererTests+ClassUnderTest.TestMethod. Make sure it is statically initialized before this test method is called.", eeTestCase.ErrorMessage);
	}

	class ClassUnderTest
	{
		[Theory]
		[NullReturningDataAttribute]
		public void TestMethod(int _) { }
	}

	class NullReturningDataAttributeAttribute : DataAttribute
	{
		public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
			MethodInfo testMethod,
			DisposalTracker disposalTracker) =>
				new(default(IReadOnlyCollection<ITheoryDataRow>)!);

		public override bool SupportsDiscoveryEnumeration() => true;
	}

	[Fact]
	public async ValueTask NonSerializableDataYieldsSingleTheoryTestCase()
	{
		var spy = SpyMessageSink.Capture();
		TestContextInternal.Current.DiagnosticMessageSink = spy;
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<NonSerializableDataClass>(nameof(NonSerializableDataClass.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(NonSerializableDataClass).FullName}.{nameof(NonSerializableDataClass.TheoryMethod)}", testCase.TestCaseDisplayName);
		var diagnostic = Assert.Single(spy.Messages.OfType<IDiagnosticMessage>());
		Assert.Equal($"Non-serializable data (of type '{typeof(NonSerializableDataAttribute).FullName}') found for '{typeof(NonSerializableDataClass).FullName}.{nameof(NonSerializableDataClass.TheoryMethod)}'; falling back to single test case.", diagnostic.Message);
	}

	class NonSerializableDataAttribute : DataAttribute
	{
		public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
			MethodInfo testMethod,
			DisposalTracker disposalTracker) =>
				new([new TheoryDataRow<object>(42), new TheoryDataRow<object>(new NonSerializableDataAttribute())]);

		public override bool SupportsDiscoveryEnumeration() => true;
	}

	class NonSerializableDataClass
	{
		[Theory, NonSerializableData]
		public void TheoryMethod(object _) { }
	}

	[Fact]
	public async ValueTask DiscoveryDisabledOnTheoryAttribute_YieldsSingleTheoryTestCase()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<NonDiscoveryOnTheoryAttribute>(nameof(NonDiscoveryOnTheoryAttribute.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(NonDiscoveryOnTheoryAttribute).FullName}.{nameof(NonDiscoveryOnTheoryAttribute.TheoryMethod)}", testCase.TestCaseDisplayName);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	class NonDiscoveryOnTheoryAttribute
	{
		public static IEnumerable<object[]> foo => [];
		public static IEnumerable<object[]> bar => [];

		[Theory(DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(foo))]
		[MemberData(nameof(bar))]
		public static void TheoryMethod(int _) { }
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public async ValueTask DiscoveryDisabledOnMemberData_YieldsSingleTheoryTestCase()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<NonDiscoveryEnumeratedData>(nameof(NonDiscoveryEnumeratedData.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(NonDiscoveryEnumeratedData).FullName}.{nameof(NonDiscoveryEnumeratedData.TheoryMethod)}", testCase.TestCaseDisplayName);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	class NonDiscoveryEnumeratedData
	{
		public static IEnumerable<object[]> foo => [];
		public static IEnumerable<object[]> bar => [];

		[Theory]
		[MemberData(nameof(foo), DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(bar), DisableDiscoveryEnumeration = true)]
		public static void TheoryMethod(int _) { }
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public async ValueTask MixedDiscoveryEnumerationOnMemberData_YieldsSingleTheoryTestCase()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<MixedDiscoveryEnumeratedData>(nameof(MixedDiscoveryEnumeratedData.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(MixedDiscoveryEnumeratedData).FullName}.{nameof(MixedDiscoveryEnumeratedData.TheoryMethod)}", testCase.TestCaseDisplayName);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	class MixedDiscoveryEnumeratedData
	{
		public static IEnumerable<object[]> foo => [];
		public static IEnumerable<object[]> bar => [];

		[Theory]
		[MemberData(nameof(foo), DisableDiscoveryEnumeration = false)]
		[MemberData(nameof(bar), DisableDiscoveryEnumeration = true)]
		public static void TheoryMethod(int _) { }
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public static async ValueTask SkippedTheoryWithNoData()
	{
		var msgs = await RunAsync(typeof(SkippedWithNoData));

		var skip = Assert.Single(msgs.OfType<ITestSkipped>());
		var skipStarting = Assert.Single(msgs.OfType<ITestStarting>(), s => s.TestUniqueID == skip.TestUniqueID);
		Assert.Equal($"{typeof(SkippedWithNoData).FullName}.{nameof(SkippedWithNoData.TestMethod)}", skipStarting.TestDisplayName);
		Assert.Equal("I have no data", skip.Reason);
	}

#pragma warning disable xUnit1003 // Theory methods must have test data

	class SkippedWithNoData
	{
		[Theory(Skip = "I have no data")]
		public void TestMethod(int _) { }
	}

#pragma warning restore xUnit1003 // Theory methods must have test data

	[Fact]
	public static async ValueTask SkippedTheoryWithData()
	{
		var msgs = await RunAsync(typeof(SkippedWithData));

		var skip = Assert.Single(msgs.OfType<ITestSkipped>());
		var skipStarting = Assert.Single(msgs.OfType<ITestStarting>(), s => s.TestUniqueID == skip.TestUniqueID);
		Assert.Equal($"{typeof(SkippedWithData).FullName}.{nameof(SkippedWithData.TestMethod)}", skipStarting.TestDisplayName);
		Assert.Equal("I have data", skip.Reason);
	}

	class SkippedWithData
	{
		[Theory(Skip = "I have data")]
		[InlineData(42)]
		[InlineData(2112)]
		public void TestMethod(int _) { }
	}

	[Fact]
	public async ValueTask TheoryWithSerializableInputDataThatIsntSerializableAfterConversion_YieldsSingleTheoryTestCase()
	{
		TestContextInternal.Current.DiagnosticMessageSink = SpyMessageSink.Capture();
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassWithExplicitConvertedData>(nameof(ClassWithExplicitConvertedData.ParameterDeclaredExplicitConversion));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
		Assert.Equal($"{typeof(ClassWithExplicitConvertedData).FullName}.{nameof(ClassWithExplicitConvertedData.ParameterDeclaredExplicitConversion)}", testCase.TestCaseDisplayName);
	}

	class ClassWithExplicitConvertedData
	{
		// Explicit conversion defined on the parameter's type
		[Theory]
		[InlineData("abc")]
		public void ParameterDeclaredExplicitConversion(Explicit e)
		{
			Assert.Equal("abc", e.Value);
		}

		public class Explicit
		{
			public string? Value { get; set; }

			public static explicit operator Explicit(string value)
			{
				return new Explicit() { Value = value };
			}

			public static explicit operator string?(Explicit e)
			{
				return e.Value;
			}
		}
	}

	[Fact]
	public async ValueTask CanSkipFromTheoryDataRow_Preenumerated()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassWithSkippedTheoryDataRows>(nameof(ClassWithSkippedTheoryDataRows.TestWithSomeSkippedTheoryRows));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		Assert.Collection(
			testCases.OrderBy(tc => tc.TestCaseDisplayName),
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Null(testCase.SkipReason);
				Assert.Equal($"{typeof(ClassWithSkippedTheoryDataRows).FullName}.{nameof(ClassWithSkippedTheoryDataRows.TestWithSomeSkippedTheoryRows)}(x: 2112)", testCase.TestCaseDisplayName);
				Assert.Null(testCase.SkipReason);
			},
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Equal("Do not run this test", testCase.SkipReason);
				Assert.Equal($"{typeof(ClassWithSkippedTheoryDataRows).FullName}.{nameof(ClassWithSkippedTheoryDataRows.TestWithSomeSkippedTheoryRows)}(x: 42)", testCase.TestCaseDisplayName);
				Assert.Equal("Do not run this test", testCase.SkipReason);
			}
		);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	class ClassWithSkippedTheoryDataRows
	{
		public static IEnumerable<ITheoryDataRow> Data =>
			[new TheoryDataRow<int>(42) { Skip = "Do not run this test" }, new TheoryDataRow<int>(2112)];

		[Theory]
		[MemberData(nameof(Data))]
		public void TestWithSomeSkippedTheoryRows(int x) =>
			Assert.Equal(96, x);
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public async ValueTask CanAddTraitsFromTheoryDataRow_PreEnumerated()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassWithTraitsOnTheoryDataRows>(nameof(ClassWithTraitsOnTheoryDataRows.TestWithTraits));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		Assert.Collection(
			testCases.OrderBy(tc => tc.TestCaseDisplayName),
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Equal("I am skipped", testCase.SkipReason);
				Assert.Equal($"{typeof(ClassWithTraitsOnTheoryDataRows).FullName}.{nameof(ClassWithTraitsOnTheoryDataRows.TestWithTraits)}(x: 2112)", testCase.TestCaseDisplayName);
				Assert.Collection(
					testCase.Traits.OrderBy(kvp => kvp.Key),
					kvp =>  // Assembly level trait
					{
						Assert.Equal("Assembly", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("Trait", traitValue);
					},
					kvp =>  // Class level trait
					{
						Assert.Equal("Class", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("ClassWithTraitsOnTheoryDataRows", traitValue);
					},
					kvp =>  // Row level trait
					{
						Assert.Equal("Number", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("2112", traitValue);
					},
					kvp =>  // Theory level trait
					{
						Assert.Equal("Theory", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("TestWithTraits", traitValue);
					}
				);
			},
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Equal($"{typeof(ClassWithTraitsOnTheoryDataRows).FullName}.{nameof(ClassWithTraitsOnTheoryDataRows.TestWithTraits)}(x: 42)", testCase.TestCaseDisplayName);
				Assert.Collection(
					testCase.Traits.OrderBy(kvp => kvp.Key),
					kvp =>  // Assembly level trait
					{
						Assert.Equal("Assembly", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("Trait", traitValue);
					},
					kvp =>  // Class level trait
					{
						Assert.Equal("Class", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("ClassWithTraitsOnTheoryDataRows", traitValue);
					},
					kvp =>  // Row level trait
					{
						Assert.Equal("Number", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("42", traitValue);
					},
					kvp =>  // Theory level trait
					{
						Assert.Equal("Theory", kvp.Key);
						var traitValue = Assert.Single(kvp.Value);
						Assert.Equal("TestWithTraits", traitValue);
					}
				);
			}
		);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Trait("Class", "ClassWithTraitsOnTheoryDataRows")]
	class ClassWithTraitsOnTheoryDataRows
	{
		public static IEnumerable<ITheoryDataRow> Data =>
			[
				new TheoryDataRow<int>(42).WithTrait("Number", "42"),
				new TheoryDataRow<int>(2112) { Skip = "I am skipped" }.WithTrait("Number", "2112"),
			];

		[Theory]
		[Trait("Theory", "TestWithTraits")]
		[MemberData(nameof(Data))]
		public void TestWithTraits(int x)
		{
			Assert.Equal(96, x);
		}
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public async ValueTask CanSetDisplayNameFromTheoryDataRow_PreEnumerated()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassWithDisplayNameOnTheoryDataRows>(nameof(ClassWithDisplayNameOnTheoryDataRows.TestWithDisplayName));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		Assert.Collection(
			testCases.OrderBy(tc => tc.TestCaseDisplayName),
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Equal("I am skipped", testCase.SkipReason);
				Assert.Equal("I am a skipped test(x: 2600)", testCase.TestCaseDisplayName);
			},
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Null(testCase.SkipReason);
				Assert.Equal("I am a special test(x: 42)", testCase.TestCaseDisplayName);
			},
			testCase =>
			{
				Assert.IsType<XunitTestCase>(testCase);
				Assert.Null(testCase.SkipReason);
				Assert.Equal($"{typeof(ClassWithDisplayNameOnTheoryDataRows).FullName}.{nameof(ClassWithDisplayNameOnTheoryDataRows.TestWithDisplayName)}(x: 2112)", testCase.TestCaseDisplayName);
			}
		);
	}

#pragma warning disable xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	class ClassWithDisplayNameOnTheoryDataRows
	{
		public static IEnumerable<ITheoryDataRow> Data =>
			[
				new TheoryDataRow<int>(42) { TestDisplayName = "I am a special test" },
				new TheoryDataRow<int>(2112),
				new TheoryDataRow<int>(2600) { Skip = "I am skipped", TestDisplayName = "I am a skipped test" },
			];

		[Theory]
		[MemberData(nameof(Data))]
		public void TestWithDisplayName(int x)
		{
			Assert.Equal(96, x);
		}
	}

#pragma warning restore xUnit1042 // The member referenced by the MemberData attribute returns untyped data rows

	[Fact]
	public async ValueTask DataDiscoverAddsDataToTracker_YieldsDelayEnumeratedTestCase()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<ClassWithDataDiscovererThatAddsToDisposalTracker>(nameof(ClassWithDataDiscovererThatAddsToDisposalTracker.TestMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = await discoverer.Discover(discoveryOptions, testMethod, factAttribute);

		var testCase = Assert.Single(testCases);
		Assert.IsType<XunitDelayEnumeratedTheoryTestCase>(testCase);
	}

	class ClassWithDataDiscovererThatAddsToDisposalTracker
	{
		class MyDataAttribute : DataAttribute
		{
			class DisposableObject : IDisposable
			{
				public void Dispose() { }
			}

			public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
				MethodInfo testMethod,
				DisposalTracker disposalTracker)
			{
				disposalTracker.Add(new DisposableObject());

				var data = new[]
				{
					new TheoryDataRow<int>(42),
					new TheoryDataRow<int>(2112),
					new TheoryDataRow<int>(2600),
				};

				return new(data);
			}

			public override bool SupportsDiscoveryEnumeration() => true;
		}

		[Theory]
		[MyData]
		public void TestMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToFalse_YieldsTestCasesWithoutIndex()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithoutIndex>(nameof(IndexedTheoryClass_WithoutIndex.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Select(tc => tc.TestCaseDisplayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithoutIndex).FullName}.{nameof(IndexedTheoryClass_WithoutIndex.TheoryMethod)}(_: 1)", displayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithoutIndex).FullName}.{nameof(IndexedTheoryClass_WithoutIndex.TheoryMethod)}(_: 2)", displayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithoutIndex).FullName}.{nameof(IndexedTheoryClass_WithoutIndex.TheoryMethod)}(_: 3)", displayName)
		);
	}

	class IndexedTheoryClass_WithoutIndex
	{
		[Theory(IncludeTestCaseIndex = false)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrue_YieldsTestCasesWithZeroPaddedIndex()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithIndex>(nameof(IndexedTheoryClass_WithIndex.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Select(tc => tc.TestCaseDisplayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithIndex).FullName}.{nameof(IndexedTheoryClass_WithIndex.TheoryMethod)}_001(_: 1)", displayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithIndex).FullName}.{nameof(IndexedTheoryClass_WithIndex.TheoryMethod)}_002(_: 2)", displayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithIndex).FullName}.{nameof(IndexedTheoryClass_WithIndex.TheoryMethod)}_003(_: 3)", displayName)
		);
	}

	class IndexedTheoryClass_WithIndex
	{
		[Theory(IncludeTestCaseIndex = true)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrue_IndexPaddingScalesWithCount()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithLargeDataSet>(nameof(IndexedTheoryClass_WithLargeDataSet.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Equal($"{typeof(IndexedTheoryClass_WithLargeDataSet).FullName}.{nameof(IndexedTheoryClass_WithLargeDataSet.TheoryMethod)}_001(_: 1)", testCases.First().TestCaseDisplayName);
		Assert.Equal($"{typeof(IndexedTheoryClass_WithLargeDataSet).FullName}.{nameof(IndexedTheoryClass_WithLargeDataSet.TheoryMethod)}_100(_: 100)", testCases.Last().TestCaseDisplayName);
	}

	class IndexedTheoryClass_WithLargeDataSet
	{
		public static IEnumerable<TheoryDataRow<int>> Data =>
			Enumerable.Range(1, 100).Select(i => new TheoryDataRow<int>(i));

		[Theory(IncludeTestCaseIndex = true)]
		[MemberData(nameof(Data))]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrueWithLabel_YieldsIndexedDisplayNameWithLabel()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithLabel>(nameof(IndexedTheoryClass_WithLabel.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Select(tc => tc.TestCaseDisplayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithLabel).FullName}.{nameof(IndexedTheoryClass_WithLabel.TheoryMethod)}_001 [smoke]", displayName),
			displayName => Assert.Equal($"{typeof(IndexedTheoryClass_WithLabel).FullName}.{nameof(IndexedTheoryClass_WithLabel.TheoryMethod)}_002 [smoke]", displayName)
		);
	}

	class IndexedTheoryClass_WithLabel
	{
		public static IEnumerable<TheoryDataRow<int>> Data =>
			[new TheoryDataRow<int>(1) { Label = "smoke" }, new TheoryDataRow<int>(2) { Label = "smoke" }];

		[Theory(IncludeTestCaseIndex = true)]
		[MemberData(nameof(Data))]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrueWithTestDisplayName_YieldsIndexedCustomDisplayName()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithTestDisplayName>(nameof(IndexedTheoryClass_WithTestDisplayName.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Select(tc => tc.TestCaseDisplayName),
			displayName => Assert.Equal("first case_001(_: 1)", displayName),
			displayName => Assert.Equal("second case_002(_: 2)", displayName)
		);
	}

	class IndexedTheoryClass_WithTestDisplayName
	{
		public static IEnumerable<TheoryDataRow<int>> Data =>
			[new TheoryDataRow<int>(1) { TestDisplayName = "first case" }, new TheoryDataRow<int>(2) { TestDisplayName = "second case" }];

		[Theory(IncludeTestCaseIndex = true)]
		[MemberData(nameof(Data))]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrueWithLabelAndTestDisplayName_TestDisplayNameTakesPrecedence()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithLabelAndTestDisplayName>(nameof(IndexedTheoryClass_WithLabelAndTestDisplayName.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		Assert.Collection(
			testCases.Select(tc => tc.TestCaseDisplayName),
			displayName => Assert.Equal("my custom name_001 [smoke]", displayName),
			displayName => Assert.Equal("my custom name_002 [smoke]", displayName)
		);
	}

	class IndexedTheoryClass_WithLabelAndTestDisplayName
	{
		public static IEnumerable<TheoryDataRow<int>> Data =>
		[
			new TheoryDataRow<int>(1) { TestDisplayName = "my custom name", Label = "smoke" },
			new TheoryDataRow<int>(2) { TestDisplayName = "my custom name", Label = "smoke" },
		];

		[Theory(IncludeTestCaseIndex = true)]
		[MemberData(nameof(Data))]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrueWithDisabledDiscovery_ShouldNotBeIndexed()
	{
		var discoverer = new TheoryDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedTheoryClass_WithDisabledDiscoveryEnumeration>(nameof(IndexedTheoryClass_WithDisabledDiscoveryEnumeration.TheoryMethod));
		var factAttribute = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttribute)).ToList();

		var displayName = Assert.Single(testCases.Select(tc => tc.TestCaseDisplayName));
		Assert.Equal($"{typeof(IndexedTheoryClass_WithDisabledDiscoveryEnumeration).FullName}.{nameof(IndexedTheoryClass_WithDisabledDiscoveryEnumeration.TheoryMethod)}", displayName);
	}

	class IndexedTheoryClass_WithDisabledDiscoveryEnumeration()
	{
		public static IEnumerable<TheoryDataRow<int>> Data =>
		[
			new TheoryDataRow<int>(1),
			new TheoryDataRow<int>(2)
		];

		[Theory(IncludeTestCaseIndex = true, DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(Data))]
		public void TheoryMethod(int _) { }
	}

	[Fact]
	public async ValueTask IncludeTestCaseIndex_SetToTrueWithMultipleCultures()
	{
		var discoverer = new CulturedTheoryAttributeDiscoverer();
		var testMethod = TestData.XunitTestMethod<IndexedCulturedTheoryClass_WithMultupleCultures>(nameof(IndexedCulturedTheoryClass_WithMultupleCultures.TheoryMethod));
		var factAttributes = testMethod.FactAttributes.FirstOrDefault() ?? throw new InvalidOperationException("Could not find fact attribute");

		var testCases = (await discoverer.Discover(discoveryOptions, testMethod, factAttributes)).ToList();

		Assert.Collection(
			testCases.OrderBy(tc => tc.TestCaseDisplayName),
			testCase => Assert.Equal($"{typeof(IndexedCulturedTheoryClass_WithMultupleCultures).FullName}.{nameof(IndexedCulturedTheoryClass_WithMultupleCultures.TheoryMethod)}_001(_: 42)[en-US]", testCase.TestCaseDisplayName),
			testCase => Assert.Equal($"{typeof(IndexedCulturedTheoryClass_WithMultupleCultures).FullName}.{nameof(IndexedCulturedTheoryClass_WithMultupleCultures.TheoryMethod)}_001(_: 42)[fr-FR]", testCase.TestCaseDisplayName),
			testCase => Assert.Equal($"{typeof(IndexedCulturedTheoryClass_WithMultupleCultures).FullName}.{nameof(IndexedCulturedTheoryClass_WithMultupleCultures.TheoryMethod)}_002(_: 2112)[en-US]", testCase.TestCaseDisplayName),
			testCase => Assert.Equal($"{typeof(IndexedCulturedTheoryClass_WithMultupleCultures).FullName}.{nameof(IndexedCulturedTheoryClass_WithMultupleCultures.TheoryMethod)}_002(_: 2112)[fr-FR]", testCase.TestCaseDisplayName)
		);
	}

	class IndexedCulturedTheoryClass_WithMultupleCultures
	{
		[CulturedTheory(cultures: ["en-US", "fr-FR"], IncludeTestCaseIndex = true)]
		[InlineData(42)]
		[InlineData(2112)]
		public void TheoryMethod(int _) { }
	}
}
