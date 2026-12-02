using System;
using System.Collections.Generic;
using System.Text;
using System.Management;
using System.Windows.Forms;

namespace WMI_Test
{
    /// <summary>
    /// Holds the WMI management objects used to connect to and query the RSMDriver WMI provider.
    /// </summary>
    class RSMDriverManagement
    {
        public ManagementScope mgmtScope;
        public ManagementObjectSearcher objSearcher = null;
        public ManagementClass mgmtClass;
    }

    /// <summary>
    /// Handles WMI events raised by the ScannerPNPEvent class (scanner attach/detach).
    /// </summary>
    class ScannerPNPEventHandler
    {
        private DriverWMITestApp mainFrm;

        /// <summary>
        /// Initialises the handler with a reference to the main form for UI callbacks.
        /// </summary>
        /// <param name="frm">Reference to the main application form.</param>
        public ScannerPNPEventHandler(ref DriverWMITestApp frm)
        {
            mainFrm = frm;
        }

        /// <summary>
        /// Called by the <see cref="ManagementEventWatcher"/> when a ScannerPNPEvent arrives.
        /// Marshals the update onto the UI thread via <see cref="DriverWMITestApp.UpdateOnScannerPNPEvent"/>.
        /// </summary>
        public void EventArrived(object sender, EventArrivedEventArgs e)
        {
            DriverWMITestApp.scannerPNPEventArg = e;
            mainFrm.BeginInvoke(new MethodInvoker(mainFrm.UpdateOnScannerPNPEvent));
        }

        /// <summary>
        /// Called when the <see cref="ManagementEventWatcher"/> stops (e.g. due to an error or explicit Stop() call).        
        /// </summary>
        public void StoppedEvent(object sender, StoppedEventArgs e)
        {

        }
    }
}
