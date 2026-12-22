using System;
using System.Runtime.InteropServices;
using Unity.XR.CompositionLayers;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace SmartXR.Showcase.Layers
{
    /// <summary>
    /// Bittet den Compositor der Quest, eine Ebene beim Abtasten zu
    /// glaetten (Supersampling) oder zu schaerfen: die Struktur
    /// <c>XrCompositionLayerSettingsFB</c> aus der Erweiterung
    /// <c>XR_FB_composition_layer_settings</c>, angehaengt an die Ebene.
    ///
    /// WARUM SELBST GEBAUT
    /// -------------------
    /// Weil weder Composition Layers 2.6 noch OpenXR 1.16 sie mitbringen:
    /// Beide kennen nur Farbskala und Farbversatz als Anhang. Die Struktur
    /// ist drei Felder lang, also steht sie hier, nach dem Muster von
    /// <c>ColorScaleBiasExtension</c> aus dem Paket.
    ///
    /// WARUM SUPERSAMPLING UND NICHT SCHAERFEN
    /// ---------------------------------------
    /// Weil Flimmern das Problem ist. Flimmern entsteht, wenn feine Schrift
    /// kleiner abgebildet wird, als sie gerechnet ist, und von Bild zu Bild
    /// andere Texel trifft. Supersampling mittelt dort ueber mehrere Texel.
    /// Schaerfen hebt Kanten an und macht genau dieses Flimmern nach Metas
    /// eigener Beschreibung eher staerker; es hilft, wenn die Tafel groesser
    /// abgebildet wird, als sie gerechnet ist, und das ist sie hier nur aus
    /// weniger als einem Meter. Die Spezifikation laesst je eine Stufe von
    /// beiden zu; wer vergleichen will, aendert <see cref="Flags"/>.
    ///
    /// WANN ES NICHTS TUT
    /// ------------------
    /// Ohne die Erweiterung (PC ueber Link, andere Laufzeiten, Editor)
    /// liefert <see cref="GetNativeStructPtr"/> null, und die Ebene geht
    /// ohne Anhang hinaus. Eine Struktur, die die Laufzeit nicht
    /// eingeschaltet hat, darf nicht in der Kette stehen; das waere ein
    /// Verstoss gegen die Spezifikation und auf manchen Laufzeiten ein Absturz.
    /// Angefordert wird die Erweiterung von <see cref="MetaLayerFilterFeature"/>.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CompositionLayer))]
    public sealed class MetaLayerFilter : CompositionLayerExtension
    {
        /// <summary>Der Name der Erweiterung, wie OpenXR ihn kennt.</summary>
        public const string Extension = "XR_FB_composition_layer_settings";

        /// <summary>XR_TYPE_COMPOSITION_LAYER_SETTINGS_FB aus openxr.h.</summary>
        private const uint StrukturTyp = 1000204000;

        /// <summary>
        /// Die Bits aus <c>XrCompositionLayerSettingsFlagsFB</c>. In OpenXR
        /// 64 Bit breit, hier int: Unity serialisiert keine ulong-Aufzaehlung
        /// und meldet sonst bei jedem Anlegen einen Fehler. Belegt sind nur
        /// die untersten Bits.
        /// </summary>
        [Flags]
        public enum Filter
        {
            None = 0,
            NormalSuperSampling = 0x1,
            QualitySuperSampling = 0x2,
            NormalSharpening = 0x4,
            QualitySharpening = 0x8,
        }

        /// <summary>
        /// Was der Compositor tun soll. Gute Stufe, weil es nur eine Ebene
        /// gibt und die Mehrkosten im Compositor damit klein bleiben.
        /// </summary>
        public Filter Flags = Filter.QualitySuperSampling;

        public override ExtensionTarget Target => ExtensionTarget.Layer;

        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct XrCompositionLayerSettingsFB
        {
            public uint type;
            public void* next;
            public ulong layerFlags;
        }

        private IntPtr speicher = IntPtr.Zero;

        /// <summary>
        /// Ob die laufende OpenXR-Sitzung die Erweiterung eingeschaltet hat.
        /// Im Editor ohne Brille und ueberall ohne OpenXR: false.
        /// </summary>
        public static bool Available
        {
            get
            {
                try { return OpenXRRuntime.IsExtensionEnabled(Extension); }
                catch (Exception) { return false; }
            }
        }

        public override unsafe void* GetNativeStructPtr()
        {
            if (Flags == Filter.None || !Available) return null;

            if (speicher == IntPtr.Zero)
                speicher = Marshal.AllocHGlobal(sizeof(XrCompositionLayerSettingsFB));

            // Jedes Mal neu beschrieben, auch next: Die Kette haengt den
            // naechsten Anhang selbst an, und ein alter Zeiger aus dem
            // letzten Aufbau zeigte sonst ins Leere.
            var s = (XrCompositionLayerSettingsFB*)speicher;
            s->type = StrukturTyp;
            s->next = null;
            s->layerFlags = (ulong)(uint)Flags;
            return s;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (speicher != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(speicher);
                speicher = IntPtr.Zero;
            }
        }
    }
}
