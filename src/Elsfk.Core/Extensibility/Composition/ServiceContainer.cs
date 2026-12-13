namespace Elsfk.Core.Extensibility.Composition;

/// <summary>依赖注入解析失败：未注册、循环依赖、构造函数无法满足等。</summary>
public sealed class ServiceResolutionException : Exception
{
    public ServiceResolutionException(string message) : base(message) { }

    public ServiceResolutionException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// 一个极小的构造函数注入容器（单例生命周期）。
/// 之所以不引入 <c>Microsoft.Extensions.DependencyInjection</c>：
/// 本工程只需要“启动时把对象接起来”，多一个 NuGet 依赖会让离线构建和答辩解释都更麻烦；
/// 这里用 150 行实现同样的能力，并且错误信息是中文的、可读的。
/// </summary>
/// <remarks>
/// 支持的注册方式：
/// <list type="bullet">
///   <item><see cref="RegisterInstance{TService}"/>：已有对象，例如配置、<see cref="Random"/>；</item>
///   <item><see cref="RegisterFactory{TService}"/>：需要延迟创建或需要手工组装的对象；</item>
///   <item><see cref="Register{TService,TImplementation}"/>：按类型注册，构造参数自动解析。</item>
/// </list>
/// 所有服务都是单例：同一个容器里 <see cref="Resolve{TService}"/> 多次返回同一实例。
/// </remarks>
public sealed class ServiceContainer
{
    private sealed class Registration
    {
        public Type? ImplementationType { get; init; }

        public object? Instance { get; init; }

        public Func<ServiceContainer, object>? Factory { get; init; }
    }

    private readonly Dictionary<Type, Registration> _registrations = new();
    private readonly Dictionary<Type, object> _singletons = new();
    private readonly object _gate = new();

    /// <summary>注册一个已经创建好的对象。</summary>
    public ServiceContainer RegisterInstance<TService>(TService instance) where TService : class
    {
        if (instance is null)
            throw new ArgumentNullException(nameof(instance));

        lock (_gate)
        {
            _registrations[typeof(TService)] = new Registration { Instance = instance };
            _singletons[typeof(TService)] = instance;
        }

        return this;
    }

    /// <summary>注册一个工厂；工厂内部可以继续 <c>Resolve</c> 其他服务。</summary>
    public ServiceContainer RegisterFactory<TService>(Func<ServiceContainer, TService> factory) where TService : class
    {
        if (factory is null)
            throw new ArgumentNullException(nameof(factory));

        lock (_gate)
        {
            _registrations[typeof(TService)] = new Registration
            {
                Factory = container => factory(container)
            };
        }

        return this;
    }

    /// <summary>注册“接口 → 实现类型”，构造参数由容器递归解析。</summary>
    public ServiceContainer Register<TService, TImplementation>()
        where TImplementation : class, TService
    {
        lock (_gate)
        {
            _registrations[typeof(TService)] = new Registration { ImplementationType = typeof(TImplementation) };
        }

        return this;
    }

    /// <summary>该服务是否已注册（不触发创建）。</summary>
    public bool IsRegistered<TService>() => IsRegistered(typeof(TService));

    /// <summary>该类型是否已注册（不触发创建）。</summary>
    public bool IsRegistered(Type serviceType)
    {
        if (serviceType is null)
            throw new ArgumentNullException(nameof(serviceType));

        lock (_gate)
            return _registrations.ContainsKey(serviceType);
    }

    /// <summary>解析服务；失败抛 <see cref="ServiceResolutionException"/>，并给出依赖链。</summary>
    public TService Resolve<TService>() where TService : class => (TService)Resolve(typeof(TService));

    /// <summary>解析服务（非泛型入口，供反射/插件场景使用）。</summary>
    public object Resolve(Type serviceType)
    {
        if (serviceType is null)
            throw new ArgumentNullException(nameof(serviceType));

        lock (_gate)
            return ResolveCore(serviceType, new List<Type>());
    }

    private object ResolveCore(Type serviceType, List<Type> chain)
    {
        if (_singletons.TryGetValue(serviceType, out object? cached))
            return cached;

        if (!_registrations.TryGetValue(serviceType, out var registration))
            throw UnknownService(serviceType, chain, null);

        if (chain.Contains(serviceType))
        {
            string path = string.Join(" -> ", chain.Append(serviceType).Select(Describe));
            throw new ServiceResolutionException($"检测到循环依赖：{path}。请检查构造函数是否互相引用。");
        }

        chain.Add(serviceType);
        try
        {
            object instance;
            if (registration.Instance is not null)
            {
                instance = registration.Instance;
            }
            else if (registration.Factory is not null)
            {
                instance = registration.Factory(this);
                if (instance is null)
                    throw new ServiceResolutionException($"服务 {Describe(serviceType)} 的工厂返回了 null。");
            }
            else if (registration.ImplementationType is not null)
            {
                instance = CreateInstance(registration.ImplementationType, chain);
            }
            else
            {
                throw new ServiceResolutionException($"服务 {Describe(serviceType)} 的注册信息不完整。");
            }

            _singletons[serviceType] = instance;
            return instance;
        }
        finally
        {
            chain.RemoveAt(chain.Count - 1);
        }
    }

    private object CreateInstance(Type implementationType, List<Type> chain)
    {
        var constructors = implementationType
            .GetConstructors()
            .OrderByDescending(constructor => constructor.GetParameters().Length)
            .ToArray();

        if (constructors.Length == 0)
            throw new ServiceResolutionException(
                $"类型 {Describe(implementationType)} 没有公开构造函数，无法通过依赖注入创建。");

        List<string>? missingReport = null;
        foreach (var constructor in constructors)
        {
            var parameters = constructor.GetParameters();
            var missing = parameters
                .Where(parameter => !IsRegistered(parameter.ParameterType) && !parameter.HasDefaultValue)
                .ToArray();

            if (missing.Length > 0)
            {
                missingReport = missing.Select(parameter => Describe(parameter.ParameterType)).ToList();
                continue;
            }

            var arguments = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                arguments[i] = IsRegistered(parameter.ParameterType)
                    ? ResolveCore(parameter.ParameterType, chain)
                    : parameter.DefaultValue;
            }

            try
            {
                return constructor.Invoke(arguments);
            }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
            {
                throw new ServiceResolutionException(
                    $"创建 {Describe(implementationType)} 时构造函数抛异常：{ex.InnerException.Message}",
                    ex.InnerException);
            }
        }

        throw new ServiceResolutionException(
            $"无法创建 {Describe(implementationType)}：构造函数依赖未注册（{string.Join(", ", missingReport ?? new List<string>())}）。");
    }

    private static ServiceResolutionException UnknownService(Type serviceType, List<Type> chain, Type? requestedBy)
    {
        string path = chain.Count == 0
            ? Describe(serviceType)
            : string.Join(" -> ", chain.Append(serviceType).Select(Describe));

        return new ServiceResolutionException(
            $"服务 {Describe(serviceType)} 未注册，无法解析。依赖链：{path}。" +
            (requestedBy is null ? string.Empty : $"（由 {Describe(requestedBy)} 请求）"));
    }

    private static string Describe(Type type) => type.IsGenericType
        ? type.Name[..Math.Max(0, type.Name.IndexOf('`'))] + "<" + string.Join(",", type.GetGenericArguments().Select(Describe)) + ">"
        : type.Name;
}
