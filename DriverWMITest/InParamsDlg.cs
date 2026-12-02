using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace WMI_Test
{
    public partial class InParamsDlg : Form
    {
        // Default scanner identity XML used as the pre-filled value for ScannerIdentity parameters.
        // Scanner ID 1 is used as a representative example; the user can edit it before accepting.
        const String strScannerIDXML = "<scanner><scannerID>1</scannerID></scanner>";
        public String inputVal;
        public DriverWMITestApp formParent;

        /// <summary>
        /// Initialises the input parameter dialog for the currently selected WMI method parameter.
        /// Pre-fills the input box with a sample value where one is known.
        /// </summary>
        /// <param name="mainform">The main application form providing context about the selected method and parameter.</param>
        public InParamsDlg(DriverWMITestApp mainform)
        {
            InitializeComponent();
            formParent = mainform;

            inputVal = String.Empty;
            int selectedIndex = formParent.iSelectedIndex;

            String[] paramNameType = formParent.strSelectedIndexValue.Split('=');
            String sampleVal = String.Empty;
           
            if ("GetDeviceTopology" == formParent.cmbWMIMethodsList.SelectedItem.ToString())
            {
                // No input parameters required for GetDeviceTopology
            }
            else if ("SwitchHostMode" == formParent.cmbWMIMethodsList.SelectedItem.ToString())
            {
                if ("ScannerIdentity" == paramNameType[0])
                {
                    inputVal = strScannerIDXML;
                    sampleVal = String.Empty;
                }
                else if ("TargetHostMode" == paramNameType[0])
                {
                    sampleVal = "Values:\n"
                        + " IBMHID (XUA-45001-1)\n"
                        + " HIDKB (XUA-45001-3)\n"
                        + " IBMTT (XUA-45001-2)\n"
                        + " SNAPI with imaging (XUA-45001-9)\n"
                        + " SNAPI without imaging (XUA-45001-10)\n"
                        + " USB CDC (XUA-45001-11)\n"
                        + " USB SSI CDC (XUA-45001-14)";
                }
                else if ("IsSilentSwitch" == paramNameType[0])
                {
                    sampleVal = "Values: true,false";
                }
                else if ("IsPermanentChange" == paramNameType[0])
                {
                    sampleVal = "Values: true,false";
                }

            }
            else if ("GetScannerCapabilityProfile" == formParent.cmbWMIMethodsList.SelectedItem.ToString())
            {
                // No input parameters required for GetScannerCapabilityProfile
            }
            else if ("RebootScanner" == formParent.cmbWMIMethodsList.SelectedItem.ToString())
            {
                if ("ScannerIdentity" == paramNameType[0])
                {
                    inputVal = strScannerIDXML;
                    sampleVal = String.Empty;
                }
            }

            this.richTextBox1.Text = inputVal;
            this.labelInParamHelp.Text = formParent.strSelectedIndexValue;
            this.labelInParamHelp.Text += "\r\n";
            this.labelInParamHelp.Text += sampleVal;
        }

        /// <summary>
        /// Accepts the entered value, updates the parameter list on the main form, and closes the dialog.
        /// </summary>
        private void btnAccept_Click(object sender, EventArgs e)
        {
            try
            {
                inputVal = this.richTextBox1.Text;
                int selectedIndex = formParent.iSelectedIndex;
                String selectedIndexVal = formParent.strSelectedIndexValue;
                formParent.listBoxDW.SelectedItem = null;
                formParent.inparams[selectedIndex] = inputVal;
                formParent.listBoxDW.Items.RemoveAt(selectedIndex);
                formParent.listBoxDW.Items.Insert(selectedIndex, (selectedIndexVal.Split('=')[0] + "=" + inputVal));
            }
            catch(Exception ex)
            {
                MessageBox.Show(this, ex.Message);
            }
            finally
            {
                this.Close();
            }
        }

        /// <summary>
        /// Cancels the input (discards any changes) and closes the dialog.
        /// </summary>
        private void btnClear_Click(object sender, EventArgs e)
        {
            this.Close();
        }
    }
}