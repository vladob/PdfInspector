using System.ComponentModel;

namespace PdfInspector.WinForms
{
    /// <summary>
    /// This is the "magic" wrapper. It holds a dictionary
    /// and tells the PropertyGrid to display the dictionary's
    /// contents as if they were properties.
    /// </summary>
    public class DictionaryPropertyGridAdapter : ICustomTypeDescriptor
    {
        private readonly IDictionary<string, string> _dictionary;

        public DictionaryPropertyGridAdapter(IDictionary<string, string> dictionary)
        {
            _dictionary = dictionary;
        }

        public PropertyDescriptorCollection GetProperties()
        {
            return GetProperties(null);
        }

        public PropertyDescriptorCollection GetProperties(Attribute[]? attributes)
        {
            List<DictionaryPropertyDescriptor> properties = new List<DictionaryPropertyDescriptor>();
            foreach (KeyValuePair<string, string> kvp in _dictionary)
            {
                properties.Add(new DictionaryPropertyDescriptor(kvp.Key, kvp.Value));
            }
            return new PropertyDescriptorCollection(properties.ToArray());
        }

        #region Other ICustomTypeDescriptor methods (we don't need them)
        public AttributeCollection GetAttributes() => TypeDescriptor.GetAttributes(this, true);
        public string GetClassName() => TypeDescriptor.GetClassName(this, true);
        public string GetComponentName() => TypeDescriptor.GetComponentName(this, true);
        public TypeConverter GetConverter() => TypeDescriptor.GetConverter(this, true);
        public EventDescriptor GetDefaultEvent() => TypeDescriptor.GetDefaultEvent(this, true);
        public PropertyDescriptor GetDefaultProperty() => null;
        public object GetEditor(Type editorBaseType) => TypeDescriptor.GetEditor(this, editorBaseType, true);
        public EventDescriptorCollection GetEvents() => TypeDescriptor.GetEvents(this, true);
        public EventDescriptorCollection GetEvents(Attribute[] attributes) => TypeDescriptor.GetEvents(this, attributes, true);
        public object GetPropertyOwner(PropertyDescriptor pd) => _dictionary;
        #endregion
    }

    /// <summary>
    /// This helper class represents a *single* entry (key-value pair)
    /// from the dictionary as a single property for the PropertyGrid.
    /// </summary>
    public class DictionaryPropertyDescriptor : PropertyDescriptor
    {
        private readonly string _key;
        private readonly string _value;

        public DictionaryPropertyDescriptor(string key, string value) : base(key, null)
        {
            _key = key;
            _value = value;
        }

        // --- These are the important overrides ---

        public override Type ComponentType => typeof(DictionaryPropertyGridAdapter);
        public override bool IsReadOnly => true; // All fields are read-only
        public override Type PropertyType => typeof(string); // All values are strings

        public override bool CanResetValue(object component) => false;
        public override object GetValue(object component) => _value;
        public override void ResetValue(object component) { }
        public override void SetValue(object component, object value) { }
        public override bool ShouldSerializeValue(object component) => false;
    }
}