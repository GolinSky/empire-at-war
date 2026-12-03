using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace EmpireAtWar.Tests.Editor
{
    // Collects every type one compiled type names, as outermost CLR full names: signatures, attributes (including
    // typeof and enum arguments), and method bodies (locals, catch types, and the operands of every instruction:
    // types, methods with their generic method arguments, fields). Generic instances are expanded, so List<Ship>
    // names Ship and CreateUi<ProductionUi>() names ProductionUi. Nested and compiler-generated types fold into their
    // outermost type because the walk recurses into them.
    internal sealed class TypeReferenceCollector
    {
        private readonly HashSet<string> _targets;

        public TypeReferenceCollector(HashSet<string> targets)
        {
            _targets = targets;
        }

        public void AddTypeDefinition(TypeDefinition type)
        {
            AddType(type.BaseType);
            AddAttributes(type);
            AddGenericParameters(type);
            foreach (InterfaceImplementation implementation in type.Interfaces)
            {
                AddType(implementation.InterfaceType);
                AddAttributes(implementation);
            }
            foreach (FieldDefinition field in type.Fields)
            {
                AddType(field.FieldType);
                AddAttributes(field);
            }
            foreach (PropertyDefinition property in type.Properties)
            {
                AddType(property.PropertyType);
                AddAttributes(property);
            }
            foreach (EventDefinition evt in type.Events)
            {
                AddType(evt.EventType);
                AddAttributes(evt);
            }
            foreach (MethodDefinition method in type.Methods)
                AddMethodDefinition(method);
            foreach (TypeDefinition nested in type.NestedTypes)
                AddTypeDefinition(nested);
        }

        private void AddMethodDefinition(MethodDefinition method)
        {
            AddType(method.ReturnType);
            AddAttributes(method);
            AddAttributes(method.MethodReturnType);
            AddGenericParameters(method);
            foreach (ParameterDefinition parameter in method.Parameters)
            {
                AddType(parameter.ParameterType);
                AddAttributes(parameter);
            }
            foreach (MethodReference overridden in method.Overrides)
                AddMethodReference(overridden);
            if (!method.HasBody)
                return;

            MethodBody body = method.Body;
            foreach (VariableDefinition variable in body.Variables)
                AddType(variable.VariableType);
            foreach (ExceptionHandler handler in body.ExceptionHandlers)
                AddType(handler.CatchType);
            foreach (Instruction instruction in body.Instructions)
            {
                switch (instruction.Operand)
                {
                    case TypeReference typeOperand:
                        AddType(typeOperand);
                        break;
                    case MethodReference methodOperand:
                        AddMethodReference(methodOperand);
                        break;
                    case FieldReference fieldOperand:
                        AddType(fieldOperand.DeclaringType);
                        AddType(fieldOperand.FieldType);
                        break;
                    case CallSite callSite:
                        AddType(callSite.ReturnType);
                        foreach (ParameterDefinition parameter in callSite.Parameters)
                            AddType(parameter.ParameterType);
                        break;
                }
            }
        }

        private void AddMethodReference(MethodReference method)
        {
            AddType(method.DeclaringType);
            AddType(method.ReturnType);
            foreach (ParameterDefinition parameter in method.Parameters)
                AddType(parameter.ParameterType);
            if (method is GenericInstanceMethod genericInstance)
                foreach (TypeReference argument in genericInstance.GenericArguments)
                    AddType(argument);
        }

        private void AddGenericParameters(IGenericParameterProvider provider)
        {
            if (!provider.HasGenericParameters)
                return;
            foreach (GenericParameter parameter in provider.GenericParameters)
            {
                AddAttributes(parameter);
                foreach (GenericParameterConstraint constraint in parameter.Constraints)
                {
                    AddType(constraint.ConstraintType);
                    AddAttributes(constraint);
                }
            }
        }

        private void AddAttributes(ICustomAttributeProvider provider)
        {
            if (!provider.HasCustomAttributes)
                return;
            foreach (CustomAttribute attribute in provider.CustomAttributes)
            {
                AddType(attribute.AttributeType);
                foreach (CustomAttributeArgument argument in attribute.ConstructorArguments)
                    AddAttributeArgument(argument);
                foreach (CustomAttributeNamedArgument named in attribute.Fields)
                    AddAttributeArgument(named.Argument);
                foreach (CustomAttributeNamedArgument named in attribute.Properties)
                    AddAttributeArgument(named.Argument);
            }
        }

        private void AddAttributeArgument(CustomAttributeArgument argument)
        {
            AddType(argument.Type);
            switch (argument.Value)
            {
                case TypeReference typeValue:
                    AddType(typeValue);
                    break;
                case CustomAttributeArgument boxed:
                    AddAttributeArgument(boxed);
                    break;
                case CustomAttributeArgument[] array:
                    foreach (CustomAttributeArgument element in array)
                        AddAttributeArgument(element);
                    break;
            }
        }

        private void AddType(TypeReference type)
        {
            while (true)
            {
                switch (type)
                {
                    case null:
                    case GenericParameter _:
                        return;
                    case GenericInstanceType genericInstance:
                        foreach (TypeReference argument in genericInstance.GenericArguments)
                            AddType(argument);
                        type = genericInstance.ElementType;
                        continue;
                    case FunctionPointerType functionPointer:
                        AddType(functionPointer.ReturnType);
                        foreach (ParameterDefinition parameter in functionPointer.Parameters)
                            AddType(parameter.ParameterType);
                        return;
                    case TypeSpecification specification:
                        type = specification.ElementType;
                        continue;
                }

                while (type.DeclaringType != null)
                    type = type.DeclaringType;
                _targets.Add(type.FullName);
                return;
            }
        }
    }
}
