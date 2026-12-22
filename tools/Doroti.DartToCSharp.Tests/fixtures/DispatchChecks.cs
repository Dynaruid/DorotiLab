// Compiled together with the translation of flutter/lib/dispatch. Calls go through the base type.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CompilerDispatchFixture.Framework;

// dispatch/boundary.dart is known to the translator but not emitted: these stand for the base
// classes of a CLR assembly, whose signatures a translation cannot change.
public class ExternalBase
{
    public virtual long calculate(long amount = 1) => amount;
}

public class ExternalGeneric
{
    public virtual T? choose<T>(T? value) => value;
}

public class ExternalPainter
{
    public virtual long paint(long area) => area;
}

public class PrivateBase
{
    internal virtual long _value { get; set; } = 11;

    public long readBase() => _value;
}

public static class DispatchChecks
{
    public static void Run(Action<bool, string> require)
    {
        Base derived = new Derived();
        require(derived.value == 42, "a getter");
        require(derived.calculate(2, 7) == 9, "an override adds an optional parameter");
        require(derived.accept("abc") == 3, "a covariant parameter");
        try
        {
            derived.accept(new object());
            require(false, "a covariant parameter rejects another type");
        }
        catch (InvalidCastException) { }
        require(((Base)new Concrete()).value == 99, "an abstract override in between");
        require(((NullableBase)new NullableDerived()).elevation == 2, "a nullable result");
        require(((object)new Description()).ToString() == "summary", "toString with an optional parameter");
        require(((RenamedBase)new RenamedDerived()).size("abcd") == 4, "a renamed parameter");
        require(new OrderDerived().run() == 1020, "reordered named parameters keep their defaults");

        ExtentBase extent = new ExtentDerived();
        extent.extent = 73;
        require(extent.extent == 73, "a getter and setter share one slot");

        List<long> values = [1, 2];
        require(ReferenceEquals(((GenericBase<List<long>>)new Leaf()).transform(values), values), "a generic base");
        require(ReferenceEquals(((GenericBase<List<long>>)new LeafGeneric<long>()).transform(values), values), "an open generic base");
        require(((GenericFieldBase<List<long>>)new GenericField<long>()).value is null, "a generic field");

        MixedBase mixed = new MixedDerived();
        require(mixed.metric == 30 && mixed.measure() == 40, "members of a mixin");
        require(((Metrics)mixed).measure() == 40, "the interface of a mixin");
        require(((MixedBase)new MixedField()).metric == 50, "a field overrides a getter");

        require(((ExternalBase)new ExternalDerived()).calculate(2) == 9, "an external base method");
        require(((ExternalPainter)new ConcretePainter()).paint(20) == 15, "an external base method, abstract in between");
        require(((ExternalGeneric)new GenericChooser()).choose("value") == "value", "an external generic method");
        require(((Doroti.Ui.Color)new RuntimeColor()).resolveFrom("context").value == 77, "Color.resolveFrom");
        var isolated = new PrivateDerived();
        require(isolated.readBase() == 11 && isolated.readDerived() == 22, "private members of two libraries");

        // Flutter's Action<T> is IntentAction<T> in Doroti; a Dart callback stays System.Action<T>.
        require(((IntentAction<RenameIntent>)new RenameAction()).invoke(new RenameIntent(73)) is 73L, "IntentAction");
        require(((IntentAction<Intent>)new ErasedRenameAction()).invoke(new Intent()) is 42L, "IntentAction<Intent>");
        long called = 0;
        new IntentCallbacks((Action<RenameIntent>)(intent => called = intent.value)).run(new RenameIntent(5));
        require(called == 5, "a callback");

        var factory = WarningFactoryBase.CreateDerived();
        require(factory is WarningFactoryDerived && factory.value == 73, "a factory of a subtype");
        require(
            typeof(DispatchChecks).Assembly.GetTypes().Any(type => type.Name == "developer" && type.GetNestedType("CreationLocation") is not null),
            "the adapter of the widget inspector keeps its name"
        );
    }
}
