namespace TestBaseClass
{
	public class BaseClass
	{
		protected static int ProtectedStatic() { return 3; }
		protected int ProtectedInstance() { return 4; }
		protected string ProtectedField = "protected-field";
		protected static string ProtectedStaticField = "protected-static-field";
		protected int ProtectedIntField = 42;
		protected internal string ProtectedInternalField = "protected-internal-field";
		protected int ProtectedProp { get; set; } = 5;
		public int MixedProp { get; protected set; } = 6;
		protected event System.EventHandler ProtectedEvent;
		protected void RaiseProtectedEvent() { ProtectedEvent?.Invoke(this, System.EventArgs.Empty); }
		protected class ProtectedNested { public int PublicField = 7; }
	}
}