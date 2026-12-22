using System;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Fuer Ressourcen, deren Uebergabe Zeit braucht, etwa ein ROS-Arm, der
    /// erst anhalten muss, bevor ein anderer ihn faehrt.
    ///
    /// Der Vermittler ruft <see cref="Release"/>, sobald ein Besitzer die
    /// Ressource verliert (entzogen oder freigegeben), und
    /// <see cref="Acquire"/>, bevor er sie einem neuen erteilt. Erteilt wird
    /// erst nach <c>ready()</c>. Kommt ein Rueckruf nicht, gilt nach
    /// <see cref="TimeoutSeconds"/> die Phase trotzdem als beendet: Eine
    /// haengende Gegenstelle darf die Ressource nicht fuer immer sperren.
    /// </summary>
    public interface IResourceHandover
    {
        /// <summary>Vom alten Besitzer weg: aufraeumen, dann <paramref name="done"/> rufen.</summary>
        void Release(IResourceOwner from, Action done);

        /// <summary>Fuer den neuen: bereitmachen, dann <paramref name="ready"/> rufen.</summary>
        void Acquire(IResourceOwner to, Action ready);

        /// <summary>Hoechstdauer je Phase in Sekunden.</summary>
        float TimeoutSeconds { get; }
    }
}
