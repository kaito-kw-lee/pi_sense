using static PiSense.LocalizationService;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace PiSense;

public partial class MainWindow
{
    JsonObject? bluetooth;
    bool sendingBt;

    void RenderRadio(JsonObject? data)
    {
        if(sendingBt)return;
        bool stateChanged = Text(bluetooth?["state"]) != Text(data?["state"]) || data == null;
        bluetooth=data;
        var r=data??new JsonObject();
        bool active=data!=null;
        bool paired=r["bonded"]?.GetValue<bool>()==true;
        bool connected=r["connected"]?.GetValue<bool>()==true;
        bool pairing=r["pairing"]?.GetValue<bool>()==true;
        bool retrying=Text(r["state"])=="retrying";
        string peer=Text(r["peer"]);
        string Flag(string k)=>r[k]?.GetValue<bool>()==true?T("On"):T("Off");
        BtAdapter.Text=active?Text(r["alias"]):T("CheckVersion");
        BtFlags.Text=active?T("Flags", Flag("powered"), Flag("connectable"), Flag("discoverable")):"";
        BtDevice.Text=peer==""?T("NoPhone"):Text(r["name"])+"    "+peer;
        if (stateChanged) BtState.SetResourceReference(TextBlock.ForegroundProperty, Text(r["state"]) switch {
            "connected" => "Good", "error" => "Error", "pairing" or "confirming" or "retrying" => "Connecting", _ => "Offline"
        });
        BtState.Text=Text(r["state"]) switch {
            "confirming"=>T("Confirming"),
            "pairing"=>T("PairWait", r["pair_seconds"]),
            "connected"=>T("ConnectedDot"),
            "standby"=>paired?T("WaitingPhone"):T("PairAgain"),
            "retrying"=>T("Retry", r["retry_seconds"]),
            "error"=>T("BtError"), _=>active?T("Unpaired"):"—"
        };
        BtDetail.Text=active?T("BtChannels")+(r["channels"]?.AsArray().Count??0)+" / 2     "+
            (Text(r["error"])!=""?Text(r["error"]):Text(r["last_error"])):"";
        BtHelp.Text=pairing?T("ChoosePhone", Text(r["alias"])):
            Text(r["result"]) switch {
            "rejected"=>T("Rejected"), "timeout"=>T("Timeout"),
            "cancelled"=>T("Cancelled"), "failed"=>T("PairFailed"),
            "bound"=>T("Bound"),
            _ when paired=>T("RetryHint"),
            _=>T("PairHint")};
        BtConnect.IsEnabled=active&&paired&&!connected&&!pairing&&!retrying;
        BtDisconnect.IsEnabled=active&&paired&&!pairing&&(connected||retrying);
        BtForget.IsEnabled=active&&peer!=""&&!pairing;
        BtPair.IsEnabled=active;
        BtPair.Tag=pairing?"pair/cancel":"pair/start";
        BtPair.Content=pairing?T("CancelPair"):T("Pair");
        var req=r["request"] as JsonObject;
        BtOverlay.Visibility=req==null?Visibility.Collapsed:Visibility.Visible;
        if(req!=null){
            BtCandidate.Text=Text(req["name"])+"\n"+Text(req["address"]);
            BtNumber.Text=Text(req["number"]);
            BtPrompt.Text=req["number"]==null?T("NoNumber"):T("Match");
        }
    }

    async void BluetoothClick(object sender,RoutedEventArgs e)
    {
        if(busy||sendingBt||pi==null||bluetooth==null)return;
        sendingBt=true;
        string action=(string)((Button)sender).Tag;
        string peer=Text(bluetooth["peer"]);
        var body=new JsonObject();
        bool Confirm(string message)=>MessageBox.Show(this,message,"Pi Sense",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        try{
            if(action=="forget"){
                if(!Confirm(T("ForgetQuestion", peer)))return;
                body["address"]=peer;
            }
            if(action=="approve"||action=="reject"){
                var req=bluetooth["request"]!;
                if(action=="approve"&&peer!=""&&peer!=Text(req["address"])&&
                   !Confirm(T("ReplacePhone", peer)))return;
                body["replace"]=peer;
                body["accept"]=action=="approve";
                body["id"]=Text(req["id"]);
                action="pair/confirm";
            }
            await pi.Send("bluetooth/"+action,body);
            ShowNotice(() => T("BtDone"));
        }
        catch(Exception ex){ShowNotice(() => "Bluetooth · "+ex.Message);}
        finally{sendingBt=false;}
    }
}
