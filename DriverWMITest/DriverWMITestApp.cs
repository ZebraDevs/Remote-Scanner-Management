using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Management;
using System.Threading;
using System.IO;
using System.Xml;

namespace WMI_Test
{
    public partial class DriverWMITestApp : Form
    {
        private WqlEventQuery wmiEventQuery;
        
        private ManagementEventWatcher mgmtEventWatcher;

        private RSMDriverManagement rsmDriverManagementObject;

        // Scanner host modes
        const String IBMHID = "XUA-45001-1";
        const String HIDKB = "XUA-45001-3";
        const String SNAPI_With_Iamging = "XUA-45001-9";
        const String SNAPI_Without_Imaging = "XUA-45001-10";
        const String IBMTT = "XUA-45001-2";
        const String USB_CDC = "XUA-45001-11";
        const String USB_SSI_CDC = "XUA-45001-14";

        // Scanner PNP event type values
        const String PNP_EVENT_TYPE_ATTACHED = "0";
        const String PNP_EVENT_TYPE_DETACHED = "1";

        // Event handlers
        private ScannerPNPEventHandler pnpEventHandler;
        public static EventArrivedEventArgs scannerPNPEventArg;
        private ManualResetEvent pollEvent = new ManualResetEvent(false);

        static public DriverWMITestApp objAppRef;
        public String hostAutoSwitchingEnabled = String.Empty;
        private String driverVersion = String.Empty;

        public bool bIsDisplay = false;
        public String[] inparams = new String[10];
        internal int iSelectedIndex;
        internal String strSelectedIndexValue;

        public DriverWMITestApp()
        {
            InitializeComponent();            
        }

        /// <summary>
        /// Connects to the WMI provider on the specified host, starts the driver service if needed,
        /// reads RSMDriver properties, and sets up the management tab page.
        /// </summary>
        /// <param name="sender">The btnConnectWMIDriver button that was clicked.</param>
        /// <param name="e">Standard event arguments.</param>
        private void btnConnectWMIDriver_Click(object sender, EventArgs e)
        {
            lblDriverWMIConnectStatus.Text = String.Empty;

            // Stop and dispose any watcher left over from a previous connection
            // to avoid leaking the old subscription and double-firing events on reconnect.
            if (mgmtEventWatcher != null)
            {
                mgmtEventWatcher.Stop();
                mgmtEventWatcher.Dispose();
                mgmtEventWatcher = null;
            }
            chkPNPEventsCapture.Checked = false;
            chkPNPEventsCapture.Enabled = false;

            ConnectionOptions options = new ConnectionOptions();
            options.Authentication = AuthenticationLevel.Packet;
            options.Impersonation = ImpersonationLevel.Impersonate;
            options.EnablePrivileges = true;

            lstWMIPorpertyList.Items.Clear();
            txtHostIP.Text = txtHostIP.Text.Trim().Equals("") ? "." : txtHostIP.Text.Trim();

            rsmDriverManagementObject = new RSMDriverManagement();
            rsmDriverManagementObject.mgmtScope = new ManagementScope("\\\\" + txtHostIP.Text + "\\root\\CIMV2", options);

            try
            {
                rsmDriverManagementObject.mgmtScope.Connect();
            }
            catch (Exception)
            {
                string errmsg = "Failed to connect\r\n\r\nPossible Reasons:\r\n"
                + "- Host Name or IP Address may be incorrect\r\n"
                + "- Currently logged-on user credentials may not be sufficient\r\n"
                + "- Firewall group policies of remote host may not be configured";
                string errcap = "Connection Error";
                MessageBox.Show(errmsg, errcap, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                lblDriverWMIConnectStatus.Text = "Not Connected";
                this.Update();
                Cursor.Current = Cursors.Arrow;
                return;
            }

            try
            {
                ManagementObjectSearcher serviceSearcher = new ManagementObjectSearcher(rsmDriverManagementObject.mgmtScope,
                new WqlObjectQuery("SELECT * FROM Win32_Service"));

                foreach (ManagementObject mo in serviceSearcher.Get())
                {
                    String name = mo["Name"].ToString();
                    String state = mo["State"].ToString();
                    if (name == "rsmdriverproviderservice" && state != "Running")
                    {
                        mo.InvokeMethod("StartService", null, null);
                    }
                }
                                
                //Enumerate RSMDriver class 
                //It will return singleton RSMDriver WMI object
                rsmDriverManagementObject.objSearcher = new ManagementObjectSearcher(rsmDriverManagementObject.mgmtScope,
                new WqlObjectQuery("SELECT * FROM RSMDriver"));

                //Update RSMDriver properties
                foreach (ManagementObject mo in rsmDriverManagementObject.objSearcher.Get())
                {
                    driverVersion = mo["version"]?.ToString() ?? String.Empty;
                    hostAutoSwitchingEnabled = mo["HostAutoSwitchingEnabled"]?.ToString() ?? String.Empty;
                }

                if (String.IsNullOrEmpty(driverVersion))
                {
                    lblDriverWMIConnectStatus.Text = "Not Connected";
                    MessageBox.Show(this,
                        "Connected to the host but no RSMDriver instance was found, or the version property is missing.\n\n" +
                        "Ensure the RSM Driver WMI provider is installed and running on the target host.",
                        "RSMDriver Not Found", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    Cursor.Current = Cursors.Arrow;
                    return;
                }
                
                lblDriverWMIConnectStatus.Text = "Connected";
                InitDriverMgmntTabPage();

                if ("TRUE" == hostAutoSwitchingEnabled.ToUpper())
                {
                    chkAutoSwitchHostMode.Checked = true;
                }

                // Set up PNP event watcher only after a successful connection,
                // then enable the capture checkbox now that the watcher is ready.
                pnpEventHandler = new ScannerPNPEventHandler(ref objAppRef);
                wmiEventQuery = new WqlEventQuery("SELECT * FROM ScannerPNPEvent");
                mgmtEventWatcher = new ManagementEventWatcher(rsmDriverManagementObject.mgmtScope, wmiEventQuery);
                mgmtEventWatcher.EventArrived += new EventArrivedEventHandler(pnpEventHandler.EventArrived);
                mgmtEventWatcher.Stopped += new StoppedEventHandler(pnpEventHandler.StoppedEvent);
                chkPNPEventsCapture.Enabled = true;
            }
            catch (Exception ex)
            {
                lblDriverWMIConnectStatus.Text = "Exception occurred. Please retry";
                MessageBox.Show(this, "An error occurred while connecting: " + ex.Message, "Connection Error", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            }
            Cursor.Current = Cursors.Arrow;
        }

        /// <summary>
        /// Scanner PNP event data
        /// </summary>
        public void UpdateOnScannerPNPEvent()
        {
            String scannerClass = scannerPNPEventArg.NewEvent.Properties["__CLASS"].Value.ToString();
            //  Scanner Information
            String scannerInfo = scannerPNPEventArg.NewEvent.Properties["ScannerInfo"].Value.ToString();
            //  EventType
            String eventType = scannerPNPEventArg.NewEvent.Properties["EventType"].Value.ToString();

            textBoxEvents.Text += scannerClass;
            textBoxEvents.Text += "-";
            if (PNP_EVENT_TYPE_ATTACHED == eventType)
            {
                textBoxEvents.Text += "Attached";
            }
            else if (PNP_EVENT_TYPE_DETACHED == eventType)
            {
                textBoxEvents.Text += "Detached";
            }
            else
            {
                textBoxEvents.Text += "invalid";
            }
            textBoxEvents.Text += "\r\n";
            
            textBoxManagementDataDW.Text += scannerClass;
            textBoxManagementDataDW.Text += ": ";
            textBoxManagementDataDW.Text += "\r\n"; 
            textBoxManagementDataDW.Text += scannerInfo;
            textBoxManagementDataDW.Text += "\r\n";            
        }

        /// <summary>
        /// Method to find the name and type of RSMDriver method parameters 
        /// </summary>
        private void updateParameterList()
        {
            listBoxDW.Items.Clear();
            ManagementBaseObject inparams = rsmDriverManagementObject.mgmtClass.GetMethodParameters(cmbWMIMethodsList.Text.Trim());

            if (inparams != null)
            {
                foreach (PropertyData propertyData in inparams.Properties)
                {
                    listBoxDW.Items.Add(propertyData.Name + "= a value of type : " + propertyData.Type);
                }
            }

            String strSelectedMethod = String.Empty;
            strSelectedMethod = cmbWMIMethodsList.SelectedItem.ToString();
            if (strSelectedMethod == "GetDeviceTopology")
            {
                HideAllPannels();
            }
            else if (strSelectedMethod == "SwitchHostMode")
            {
                HideAllPannels();
                pnlSwitchHostMode.Visible = true;
                cmbHostMode.SelectedIndex = 0;
                txtSwitchHostScannerID.Enabled = true;
            }
            else if (strSelectedMethod == "GetScannerCapabilityProfile")
            {
                HideAllPannels();
                pnlScannerCapability.Visible = true;
            }
            else if (strSelectedMethod == "RebootScanner")
            {
                HideAllPannels();
                pnlReboot.Visible = true;
            }
            else if (strSelectedMethod == "UpdateAttributeMetaFile")
            {
                HideAllPannels();
                pnlAtributeMeta.Visible = true;
            }
            else if (strSelectedMethod == "SwitchCDCDevices")
            {
                HideAllPannels();
                pnlSwitchHostMode.Visible = true;
                txtSwitchHostScannerID.Enabled = false;
                cmbHostMode.SelectedIndex = 2;
            }
            else
            {
                HideAllPannels();
            }
        }
        
        /// <summary>
        /// Invokes the GetDeviceTopology WMI method and displays the returned XML topology.
        /// </summary>
        private void ExecuteGetDeviceTopology()
        {
            try
            {
                ManagementObject mgmtObject = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Execute the method and obtain the return values.
                ManagementBaseObject outParams = mgmtObject.InvokeMethod("GetDeviceTopology", null, null);
                
                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters:");
                textBoxManagementDataDW.AppendText("\r\n======================\r\n");
                textBoxManagementDataDW.AppendText("DeviceTopology: \r\n--------------------------------\r\n" + IndentXMLString(outParams["DeviceTopology"].ToString().Replace("\n", "\r\n")));
                textBoxManagementDataDW.AppendText("\r\n\n");
                textBoxManagementDataDW.AppendText("ReturnValue: \r\n----------------------------------\r\n" + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Formats an unformatted XML string with indentation.
        /// </summary>
        /// <param name="xml">Unformatted XML input.</param>
        /// <returns>Indented XML string, or empty string if the input is invalid.</returns>
        private static string IndentXMLString(string xml)
        {
            try
            {
                XmlDocument xmlDoc = new XmlDocument();
                xmlDoc.LoadXml(xml);

                using (MemoryStream memoryStream = new MemoryStream())
                using (XmlTextWriter xmlTextWriter = new XmlTextWriter(memoryStream, Encoding.Unicode))
                {
                    xmlTextWriter.Formatting = Formatting.Indented;
                    xmlDoc.WriteContentTo(xmlTextWriter);
                    xmlTextWriter.Flush();

                    memoryStream.Seek(0, SeekOrigin.Begin);
                    using (StreamReader sr = new StreamReader(memoryStream))
                    {
                        return sr.ReadToEnd();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
                return string.Empty;
            }
        }

        /// <summary>
        /// Invokes the SwitchCDCDevices WMI method to switch all CDC-connected scanners to the selected host mode.
        /// </summary>
        private void ExecuteSwitchCDCDevices()
        {
            try
            {
                ManagementObject classInstance = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Obtain in-parameters for the method
                ManagementBaseObject inParams = classInstance.GetMethodParameters("SwitchCDCDevices");

                inParams["IsPermanentChange"] = chkIsPermanant.Checked;
                inParams["IsSilentSwitch"] = chkIsSilentSwitch.Checked;

                switch (cmbHostMode.SelectedIndex)
                {
                    case 0:
                        inParams["TargetHostMode"] = HIDKB;
                        break;
                    case 1:
                        inParams["TargetHostMode"] = IBMHID;
                        break;
                    case 2:
                        inParams["TargetHostMode"] = SNAPI_With_Iamging;
                        break;
                    case 3:
                        inParams["TargetHostMode"] = SNAPI_Without_Imaging;
                        break;
                    case 4:
                        inParams["TargetHostMode"] = IBMTT;
                        break;
                    case 5:
                        inParams["TargetHostMode"] = USB_CDC;
                        break;
                    case 6:
                        inParams["TargetHostMode"] = USB_SSI_CDC;
                        break;
                }

                // Execute the method and obtain the return values.
                ManagementBaseObject outParams = classInstance.InvokeMethod("SwitchCDCDevices", inParams, null);

                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters:");
                textBoxManagementDataDW.AppendText("\r\n");
                textBoxManagementDataDW.AppendText("ReturnValue: " + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Invokes the SwitchHostMode WMI method to switch the specified scanner to the selected host mode.
        /// </summary>
        private void ExecuteSwitchHostMode()
        {
            try
            {
                ManagementObject mgmtObject = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Obtain in-parameters for the method
                ManagementBaseObject inParams = mgmtObject.GetMethodParameters("SwitchHostMode");

               inParams["IsPermanentChange"] = chkIsPermanant.Checked;
               inParams["IsSilentSwitch"] = chkIsSilentSwitch.Checked;

               StringBuilder sbSwitchingScanners = new StringBuilder();
               sbSwitchingScanners.Append("<scanner><scannerID>");
               sbSwitchingScanners.Append(txtSwitchHostScannerID.Text);
               sbSwitchingScanners.Append("</scannerID></scanner>");

               inParams["ScannerIdentity"] = sbSwitchingScanners.ToString();

               switch(cmbHostMode.SelectedIndex)
               {
                   case 0:
                       inParams["TargetHostMode"] = HIDKB ;
                       break;
                   case 1:
                       inParams["TargetHostMode"] = IBMHID;
                       break;
                   case 2:
                       inParams["TargetHostMode"] = SNAPI_With_Iamging;
                       break;
                   case 3:
                       inParams["TargetHostMode"] = SNAPI_Without_Imaging;
                       break;
                   case 4:
                       inParams["TargetHostMode"] = IBMTT;
                       break;
                   case 5:
                       inParams["TargetHostMode"] = USB_CDC;
                       break;
                   case 6:
                       inParams["TargetHostMode"] = USB_SSI_CDC;
                       break;
                }
                
                // Execute the method and obtain the return values.
                ManagementBaseObject outParams = mgmtObject.InvokeMethod("SwitchHostMode", inParams, null);

                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters:");
                textBoxManagementDataDW.AppendText("\r\n");
                textBoxManagementDataDW.AppendText("ReturnValue: " + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Invokes the GetScannerCapabilityProfile WMI method and displays the returned capability profile.
        /// </summary>
        private void ExecuteGetScannerCapabilityProfile()
        {
            try
            {
                ManagementObject classInstance = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Obtain in-parameters for the method
                ManagementBaseObject inParams = classInstance.GetMethodParameters("GetScannerCapabilityProfile");

                inParams["ScannerIdentity"] = txtGetCapaScannerID.Text;

                // Execute the method and obtain the return values.
                ManagementBaseObject outParams = classInstance.InvokeMethod("GetScannerCapabilityProfile", inParams, null);

                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters[GetScannerCapabilityProfile]:");
                textBoxManagementDataDW.AppendText("CapabilityProfile: " + outParams["CapabilityProfile"]);
                textBoxManagementDataDW.AppendText("ReturnValue: " + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Invokes the RebootScanner WMI method for the specified scanner or group.
        /// </summary>
        private void ExecuteRebootScanner()
        {
            try
            {
                ManagementObject mgmtObject = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Obtain in-parameters for the method
                ManagementBaseObject inParams = mgmtObject.GetMethodParameters("RebootScanner");
 
                StringBuilder sbRebootScanners = new StringBuilder();
                if (rbIndividual.Checked)
                {
                    sbRebootScanners.Append("<scanner><scannerID>");
                    sbRebootScanners.Append(txtScannerID.Text);
                    sbRebootScanners.Append("</scannerID></scanner>");
                }
                if (rbGroup.Checked)
                {
                    sbRebootScanners.Append("<scanner><group>*</group></scanner>");
                }
                inParams["ScannerIdentity"] = sbRebootScanners.ToString();
 
                // Execute the method and obtain the return values.
                ManagementBaseObject outParams = mgmtObject.InvokeMethod("RebootScanner", inParams, null);

                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters[RebootScanner]:");
                textBoxManagementDataDW.AppendText("ReturnValue: " + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Invokes the UpdateAttributeMetaFile WMI method with the selected attribute meta file path.
        /// </summary>
        private void ExecuteUpdateAttributeMetaFile()
        {
            try
            {
                ManagementObject mgmtObject = new ManagementObject(rsmDriverManagementObject.mgmtScope,
                    new ManagementPath("RSMDriver.Version='" + driverVersion + "'"), null);

                // Obtain in-parameters for the method
                ManagementBaseObject inParams = mgmtObject.GetMethodParameters("UpdateAttributeMetaFile");
                inParams["AttributeMetaFilePath"] = txtAtribMetaPath.Text;

                ManagementBaseObject outParams = mgmtObject.InvokeMethod("UpdateAttributeMetaFile", inParams, null);

                // List outParams
                textBoxManagementDataDW.AppendText("Out parameters[UpdateAttributeMetaFile]:");
                textBoxManagementDataDW.AppendText("ReturnValue: " + outParams["ReturnValue"]);
                textBoxManagementDataDW.AppendText("\r\n");
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while trying to execute the WMI method: " + ex.Message);
            }
        }

        /// <summary>
        /// Populates the WMI methods and properties lists and enables the management controls.
        /// </summary>
        /// <returns><c>true</c> on success; <c>false</c> if an exception occurred.</returns>
        public bool InitDriverMgmntTabPage()
        {
            lock (this)
            {
                try
                {
                    cmbWMIMethodsList.Items.Clear();

                    rsmDriverManagementObject.mgmtClass = new ManagementClass();
                    rsmDriverManagementObject.mgmtClass.Scope = rsmDriverManagementObject.mgmtScope;
                    rsmDriverManagementObject.mgmtClass.Path = new ManagementPath("RSMDriver");

                    // Enumerate RSMDriver Management Class Methods and populate the "Method" combo box
                    foreach (MethodData mm in rsmDriverManagementObject.mgmtClass.Methods)
                    {
                        if (mm.Name != "GetScannerCapabilityProfile")
                            cmbWMIMethodsList.Items.Add(mm.Name);
                    }
                    cmbWMIMethodsList.SelectedIndex = 0;

                    // Enumerate Management class properties and populate the "Properties" list box
                    foreach (PropertyData pp in rsmDriverManagementObject.mgmtClass.Properties)
                    {
                        lstWMIPorpertyList.Items.Add(pp.Name);
                    }

                    groupBoxExecDW.Enabled = true;
                    groupBoxQuery.Enabled = true;
                    // chkPNPEventsCapture is intentionally left disabled here;
                    // it is enabled only after mgmtEventWatcher is successfully created.
                    textBoxEvents.Enabled = true;
                    chkAutoSwitchHostMode.Enabled = true;

                    this.Update();
                    return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Failed to initialise the management tab: " + ex.Message, "Initialisation Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
            }
        }

        /// <summary>
        /// Query WMI properties event 
        /// </summary>
        /// <param name="sender">The btnQueryProperty button that was clicked.</param>
        /// <param name="e">Standard event arguments.</param>
        private void btnQueryProperty_Click(object sender, EventArgs e)
        {
            try
            {
                String selectedProperty;
                if (null != lstWMIPorpertyList.SelectedItem)
                {
                    selectedProperty = lstWMIPorpertyList.SelectedItem.ToString().Trim();
                }
                else
                {
                    return;
                }

                ManagementObjectSearcher mgmtObjectSearch = new ManagementObjectSearcher("root\\CIMV2", "SELECT * FROM RSMDriver");

                foreach (ManagementObject queryObj in mgmtObjectSearch.Get())
                {
                    textBoxManagementDataDW.AppendText("RSMDriver Instance Property:");
                    textBoxManagementDataDW.AppendText(selectedProperty);
                    textBoxManagementDataDW.AppendText(":");
                    if (null != queryObj[selectedProperty])
                    {
                        textBoxManagementDataDW.AppendText(queryObj[selectedProperty].ToString());
                    }
                    textBoxManagementDataDW.AppendText("\r\n");
                }
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while querying for WMI data: " + ex.Message);
            }
        }

        /// <summary>
        /// Query WMI methods event
        /// </summary>
        /// <param name="sender">The btnQueryMethod button that was clicked.</param>
        /// <param name="e">Standard event arguments.</param>
        private void btnQueryMethod_Click(object sender, EventArgs e)
        {
            String strWMIMethodSelected = String.Empty;
            try
            {
                if (cmbWMIMethodsList.SelectedItem != null)
                {
                    strWMIMethodSelected = cmbWMIMethodsList.SelectedItem.ToString();
                }
                else
                {
                    MessageBox.Show("Enter input");
                }

                if (strWMIMethodSelected == "GetDeviceTopology")
                {
                    ExecuteGetDeviceTopology();
                }
                else if (strWMIMethodSelected == "SwitchHostMode")
                {
                    ExecuteSwitchHostMode();
                }
                else if (strWMIMethodSelected == "SwitchCDCDevices")
                {
                    ExecuteSwitchCDCDevices();
                }
                else if (strWMIMethodSelected == "GetScannerCapabilityProfile")
                {
                    ExecuteGetScannerCapabilityProfile();
                }
                else if (strWMIMethodSelected == "RebootScanner")
                {
                    ExecuteRebootScanner();
                }
                else if (strWMIMethodSelected == "UpdateAttributeMetaFile")
                {
                    ExecuteUpdateAttributeMetaFile();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "An error occurred while executing the WMI method: " + ex.Message, "Execution Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Selected WMI method changed event
        /// </summary>
        /// <param name="sender">The cmbWMIMethodsList combo box whose selected item changed.</param>
        /// <param name="e">Standard event arguments.</param>
        private void cmbWMIMethodsList_SelectedIndexChanged(object sender, EventArgs e)
        {
            updateParameterList();
        }

        /// <summary>
        /// Opens the input parameter dialog when a method parameter entry is selected.
        /// </summary>
        /// <param name="sender">The listBoxDW list box whose selected item changed.</param>
        /// <param name="e">Standard event arguments.</param>
        private void listBoxDW_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (null != this.listBoxDW.SelectedItem)
            {
                iSelectedIndex = this.listBoxDW.SelectedIndex;
                strSelectedIndexValue = this.listBoxDW.SelectedItem.ToString();
                this.listBoxDW.SelectedItem = null;
                InParamsDlg inparamDlg = new InParamsDlg(this);
                inparamDlg.ShowDialog();
            }
        }

        /// <summary>
        /// Scanner host mode auto switching event
        /// </summary>
        /// <param name="sender">The chkAutoSwitchHostMode checkbox whose checked state changed.</param>
        /// <param name="e">Standard event arguments.</param>
        private void chkAutoSwitchHostMode_CheckedChanged(object sender, EventArgs e)
        {
            if (rsmDriverManagementObject == null || rsmDriverManagementObject.mgmtScope == null
                || !rsmDriverManagementObject.mgmtScope.IsConnected)
            {
                MessageBox.Show(this, "Not connected. Please connect to a host before changing this setting.",
                    "Not Connected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                // Revert the checkbox to its previous state without re-triggering this event
                chkAutoSwitchHostMode.CheckedChanged -= chkAutoSwitchHostMode_CheckedChanged;
                chkAutoSwitchHostMode.Checked = !chkAutoSwitchHostMode.Checked;
                chkAutoSwitchHostMode.CheckedChanged += chkAutoSwitchHostMode_CheckedChanged;
                return;
            }

            try
            {
                // Use the already-connected scope so the update targets the correct host,
                // not the local machine (which a plain namespace string would always do).
                ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    rsmDriverManagementObject.mgmtScope,
                    new WqlObjectQuery("SELECT * FROM RSMDriver"));
                const string selectedProperty = "HostAutoSwitchingEnabled";

                foreach (ManagementObject queryObj in searcher.Get())
                {
                    queryObj.SetPropertyValue(selectedProperty, chkAutoSwitchHostMode.Checked);
                    queryObj.Put();
                }
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "An error occurred while querying for WMI data: " + ex.Message);
            }
        }

        /// <summary>
        /// Starts or stops the PNP event watcher when the checkbox state changes.
        /// </summary>
        /// <param name="sender">The chkPNPEventsCapture checkbox whose checked state changed.</param>
        /// <param name="e">Standard event arguments.</param>
        private void chkPNPEventsCapture_CheckedChanged(object sender, EventArgs e)
        {
            if (mgmtEventWatcher == null)
            {
                // Watcher not yet initialised (should not be reachable because the
                // checkbox is only enabled after a successful watcher creation).
                chkPNPEventsCapture.Checked = false;
                return;
            }

            if (chkPNPEventsCapture.Checked)
            {
                mgmtEventWatcher.Start();
            }
            else
            {
                mgmtEventWatcher.Stop();
            }
        }

        /// <summary>
        /// Main form load event
        /// </summary>
        /// <param name="sender">The DriverWMITestApp form being loaded.</param>
        /// <param name="e">Standard event arguments.</param>
        private void DriverWMITestApp_Load(object sender, EventArgs e)
        {
            HideAllPannels();
        }

        /// <summary>
        /// Enable scanner ID text box for individual scanner event
        /// </summary>
        /// <param name="sender">The rbIndividual radio button whose checked state changed.</param>
        /// <param name="e">Standard event arguments.</param>
        private void rbIndividual_CheckedChanged(object sender, EventArgs e)
        {
            txtScannerID.Enabled = rbIndividual.Checked;
        }

        /// <summary>
        /// Select attribute meta file event
        /// </summary>
        /// <param name="sender">The btnBrowseAtribMeta button that was clicked.</param>
        /// <param name="e">Standard event arguments.</param>
        private void btnBrowseAtribMeta_Click(object sender, EventArgs e)
        {
            openFileDialogAttribMetaFile.ShowDialog();
            txtAtribMetaPath.Text = openFileDialogAttribMetaFile.FileName;
        }

        /// <summary>
        /// Clear the output results event
        /// </summary>
        /// <param name="sender">The btnClear button that was clicked.</param>
        /// <param name="e">Standard event arguments.</param>
        private void btnClear_Click(object sender, EventArgs e)
        {
            textBoxManagementDataDW.Clear();
            textBoxEvents.Clear();
        }

        /// <summary>
        /// Hide all UI panels
        /// </summary>
        private void HideAllPannels()
        {
            pnlReboot.Visible = false;
            pnlSwitchHostMode.Visible = false;
            pnlAtributeMeta.Visible = false;
            pnlScannerCapability.Visible = false;
        }
     }
}