using System;
using System.Reflection;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Reflection boundary for the editor-only outer-loop Play tools. Runtime fields are private
	/// on purpose; every missing name throws here so a probe fails loudly instead of reading zero.
	/// </summary>
	public static class OuterLoopPlayReflection
	{
		private const BindingFlags InstanceAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		public static object GetField(object target, string name)
		{
			if (target == null) throw new ArgumentNullException("target", "Cannot read " + name + " from null.");
			Type type = target.GetType();
			while (type != null)
			{
				FieldInfo field = type.GetField(name, InstanceAll);
				if (field != null) return field.GetValue(target);
				type = type.BaseType;
			}
			throw new MissingFieldException(target.GetType().FullName, name);
		}

		public static T GetField<T>(object target, string name)
		{
			object value = GetField(target, name);
			return value == null ? default(T) : (T)value;
		}

		public static void SetField(object target, string name, object value)
		{
			if (target == null) throw new ArgumentNullException("target");
			Type type = target.GetType();
			while (type != null)
			{
				FieldInfo field = type.GetField(name, InstanceAll);
				if (field != null)
				{
					field.SetValue(target, value);
					return;
				}
				type = type.BaseType;
			}
			throw new MissingFieldException(target.GetType().FullName, name);
		}

		public static object Call(object target, string name, params object[] args)
		{
			if (target == null) throw new ArgumentNullException("target", "Cannot call " + name + " on null.");
			int count = args != null ? args.Length : 0;
			MethodInfo match = null;
			foreach (MethodInfo method in target.GetType().GetMethods(InstanceAll))
			{
				if (method.Name != name || method.GetParameters().Length != count) continue;
				if (match != null) throw new AmbiguousMatchException(target.GetType().FullName + "." + name + " has " + count + "-arg overloads");
				match = method;
			}
			if (match == null) throw new MissingMethodException(target.GetType().FullName, name);
			return match.Invoke(target, args);
		}
	}
}
