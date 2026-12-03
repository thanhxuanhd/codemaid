using EnvDTE;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using SteveCadwallader.CodeMaid.Model.CodeItems;
using System;
using System.Globalization;
using System.Windows.Data;

namespace SteveCadwallader.CodeMaid.UI.Converters
{
    /// <summary>
    /// Converts a code item into a Visual Studio image moniker.
    /// </summary>
    /// <remarks>
    /// Monikers come from the Visual Studio image catalog, so the icons match the rest of the IDE,
    /// are crisp at any DPI and are re-colored automatically for the active theme.
    /// </remarks>
    public class CodeItemToMonikerConverter : IValueConverter
    {
        /// <summary>
        /// The default <see cref="CodeItemToMonikerConverter" />.
        /// </summary>
        public static CodeItemToMonikerConverter Default = new CodeItemToMonikerConverter();

        /// <summary>
        /// Converts a value.
        /// </summary>
        /// <param name="value">The value produced by the binding source.</param>
        /// <param name="targetType">The type of the binding target property.</param>
        /// <param name="parameter">The converter parameter to use.</param>
        /// <param name="culture">The culture to use in the converter.</param>
        /// <returns>The image moniker, or an empty moniker if the item has no image.</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is BaseCodeItem codeItem ? GetMoniker(codeItem) : default(ImageMoniker);
        }

        /// <summary>
        /// Converts a value.
        /// </summary>
        /// <param name="value">The value that is produced by the binding target.</param>
        /// <param name="targetType">The type to convert to.</param>
        /// <param name="parameter">The converter parameter to use.</param>
        /// <param name="culture">The culture to use in the converter.</param>
        /// <returns>A converted value. If the method returns null, the valid null value is used.</returns>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Gets the image moniker for the specified code item.
        /// </summary>
        /// <param name="codeItem">The code item.</param>
        /// <returns>The image moniker, or an empty moniker if the item has no image.</returns>
        internal static ImageMoniker GetMoniker(BaseCodeItem codeItem)
        {
            var access = GetAccess(codeItem as BaseCodeItemElement);

            switch (codeItem.Kind)
            {
                case KindCodeItem.Class: return Pick(access, KnownMonikers.ClassPublic, KnownMonikers.ClassInternal, KnownMonikers.ClassProtected, KnownMonikers.ClassPrivate);
                case KindCodeItem.Delegate: return Pick(access, KnownMonikers.DelegatePublic, KnownMonikers.DelegateInternal, KnownMonikers.DelegateProtected, KnownMonikers.DelegatePrivate);
                case KindCodeItem.Enum: return Pick(access, KnownMonikers.EnumerationPublic, KnownMonikers.EnumerationInternal, KnownMonikers.EnumerationProtected, KnownMonikers.EnumerationPrivate);
                case KindCodeItem.Event: return Pick(access, KnownMonikers.EventPublic, KnownMonikers.EventInternal, KnownMonikers.EventProtected, KnownMonikers.EventPrivate);
                case KindCodeItem.Interface: return Pick(access, KnownMonikers.InterfacePublic, KnownMonikers.InterfaceInternal, KnownMonikers.InterfaceProtected, KnownMonikers.InterfacePrivate);
                case KindCodeItem.Struct: return Pick(access, KnownMonikers.StructurePublic, KnownMonikers.StructureInternal, KnownMonikers.StructureProtected, KnownMonikers.StructurePrivate);

                case KindCodeItem.Field:
                    var field = (CodeItemField)codeItem;
                    if (field.IsEnumItem) return Pick(access, KnownMonikers.EnumerationItemPublic, KnownMonikers.EnumerationItemInternal, KnownMonikers.EnumerationItemProtected, KnownMonikers.EnumerationItemPrivate);
                    if (field.IsConstant) return Pick(access, KnownMonikers.ConstantPublic, KnownMonikers.ConstantInternal, KnownMonikers.ConstantProtected, KnownMonikers.ConstantPrivate);
                    return Pick(access, KnownMonikers.FieldPublic, KnownMonikers.FieldInternal, KnownMonikers.FieldProtected, KnownMonikers.FieldPrivate);

                // Visual Studio uses the method image for constructors and destructors as well.
                case KindCodeItem.Constructor:
                case KindCodeItem.Destructor:
                case KindCodeItem.Method: return Pick(access, KnownMonikers.MethodPublic, KnownMonikers.MethodInternal, KnownMonikers.MethodProtected, KnownMonikers.MethodPrivate);

                case KindCodeItem.Indexer:
                case KindCodeItem.Property: return Pick(access, KnownMonikers.PropertyPublic, KnownMonikers.PropertyInternal, KnownMonikers.PropertyProtected, KnownMonikers.PropertyPrivate);

                case KindCodeItem.Region: return KnownMonikers.BlockSelection;

                default: return default;
            }
        }

        private enum Access
        {
            Public,
            Internal,
            Protected,
            Private
        }

        private static ImageMoniker Pick(Access access, ImageMoniker publicMoniker, ImageMoniker internalMoniker, ImageMoniker protectedMoniker, ImageMoniker privateMoniker)
        {
            switch (access)
            {
                case Access.Internal: return internalMoniker;
                case Access.Protected: return protectedMoniker;
                case Access.Private: return privateMoniker;
                default: return publicMoniker;
            }
        }

        private static Access GetAccess(BaseCodeItemElement codeItem)
        {
            if (codeItem == null) return Access.Public;

            switch (codeItem.Access)
            {
                case vsCMAccess.vsCMAccessProject:
                case vsCMAccess.vsCMAccessAssemblyOrFamily: return Access.Internal;
                case vsCMAccess.vsCMAccessProjectOrProtected:
                case vsCMAccess.vsCMAccessProtected: return Access.Protected;
                case vsCMAccess.vsCMAccessPrivate: return Access.Private;
                default: return Access.Public;
            }
        }
    }
}
