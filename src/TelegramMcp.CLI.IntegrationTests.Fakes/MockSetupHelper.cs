namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;

/// <summary>Passes the call of the test method that sets up a mock from the test process to the CLI process as text.</summary>
public static class MockSetupHelper
{
    /// <summary>Converts the setup method call to text that the CLI process can resolve.</summary>
    /// <typeparam name="TService">The service to mock.</typeparam>
    /// <param name="setUpMock">The call of a static method that takes the mock as the first argument.</param>
    /// <returns>The JSON array with the declaring type, the method name and the JSON values of the other arguments.</returns>
    /// <exception cref="ArgumentException">The expression is not a call of such a method.</exception>
    public static string FormatMethodCall<TService>(Expression<Action<TService>> setUpMock)
        where TService : class
    {
        if (setUpMock.Body is not MethodCallExpression { Method.IsStatic: true } setupCall ||
            setupCall.Arguments.FirstOrDefault() != setUpMock.Parameters[0])
        {
            throw new ArgumentException("The mock setup must be a call of a static method that takes the mock as the first argument.", nameof(setUpMock));
        }

        IEnumerable<string> values = setupCall.Arguments.Skip(1).Select(SerializeValue);
        string[] callParts = [setupCall.Method.DeclaringType!.AssemblyQualifiedName!, setupCall.Method.Name, .. values];
        return JsonSerializer.Serialize(callParts);
    }

    /// <summary>Finds the setup method in the test assembly and restores its argument values.</summary>
    /// <param name="methodCall">The text created by <see cref="FormatMethodCall"/>.</param>
    /// <returns>The setup method and the values of the arguments that follow the mock.</returns>
    /// <exception cref="InvalidOperationException">The method does not exist.</exception>
    public static (MethodInfo Method, object?[] Values) ResolveMethodCall(string methodCall)
    {
        var callParts = JsonSerializer.Deserialize<string[]>(methodCall)!;
        Type declaringType = Type.GetType(callParts[0], throwOnError: true)!;
        MethodInfo method = declaringType.GetMethod(callParts[1], BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"The mock setup method {callParts[1]} is not found in {declaringType}.");

        IEnumerable<object?> values = method.GetParameters().Skip(1)
            .Zip(callParts.Skip(2), (parameter, value) => JsonSerializer.Deserialize(value, parameter.ParameterType));
        return (method, [.. values]);
    }

    private static string SerializeValue(Expression argument)
    {
        var value = Expression.Lambda(argument).Compile().DynamicInvoke();
        return JsonSerializer.Serialize(value, argument.Type);
    }
}
