using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Wer den Schalter einer globalen Einstellung zeigt.
    ///
    /// Globale Einstellungen ("frames in front", "panels as layers",
    /// Sprache) sind keine exklusiven Ressourcen, sondern Werte mit einem
    /// Bedienort: Sie gelten fuer alle, aber nur einer soll den Schalter
    /// zeigen, sonst stehen in einer Szene mit drei Bausteinen drei Schalter
    /// fuer dasselbe. Wer den Anspruch auf <see cref="ResourceKey.Setting"/>
    /// haelt (Kapazitaet 1), zeigt seinen Schalter; alle anderen blenden ihn
    /// aus und bekommen ihn zurueck, sobald der Halter freigibt.
    /// </summary>
    public static class SettingControl
    {
        /// <summary>
        /// Beansprucht den Bedienort einer Einstellung und blendet
        /// <paramref name="control"/> ein, solange der Anspruch erteilt ist.
        /// Freigeben (etwa beim Zerstoeren) ueber <see cref="Claim.Release"/>.
        /// </summary>
        public static Claim Bind(IResourceOwner owner, string setting, GameObject control, int priority = 0)
        {
            Claim c = ResourceArbiter.Request(owner, ResourceKey.Setting(setting), priority);
            void Zeigen(Claim x)
            {
                if (control == null) return;
                bool an = x.IsGranted;
                if (control.activeSelf != an) control.SetActive(an);
            }
            c.Granted += Zeigen;
            c.Revoked += Zeigen;
            c.Released += Zeigen;
            Zeigen(c);
            return c;
        }
    }
}
