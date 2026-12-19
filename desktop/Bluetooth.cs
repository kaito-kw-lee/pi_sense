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
        bluetooth=data;
        var r=data??new JsonObject();
        bool active=data!=null;
        bool paired=r["bonded"]?.GetValue<bool>()==true;
        bool connected=r["connected"]?.GetValue<bool>()==true;
        bool pairing=r["pairing"]?.GetValue<bool>()==true;
        bool retrying=Text(r["state"])=="retrying";
        string peer=Text(r["peer"]);
        string Flag(string k)=>r[k]?.GetValue<bool>()==true?"켜짐":"꺼짐";
        BtAdapter.Text=active?Text(r["alias"]):"Pi 연결 및 서비스 버전을 확인하세요.";
        BtFlags.Text=active?$"전원 {Flag("powered")}    ·    연결 허용 {Flag("connectable")}    ·    검색 허용 {Flag("discoverable")}":"";
        BtDevice.Text=peer==""?"등록된 기기 없음":Text(r["name"])+"    "+peer;
        BtState.Text=Text(r["state"]) switch {
            "confirming"=>"등록 승인 대기",
            "pairing"=>$"등록 대기 중  ·  {r["pair_seconds"]}초",
            "connected"=>"●  연결됨",
            "standby"=>paired?"스마트폰 연결 대기":"스마트폰을 다시 등록하세요.",
            "retrying"=>$"재연결 중  ·  {r["retry_seconds"]}초",
            "error"=>"Bluetooth 오류", _=>active?"미등록":"—"
        };
        BtDetail.Text=active?"HID 채널  "+(r["channels"]?.AsArray().Count??0)+" / 2     "+
            (Text(r["error"])!=""?Text(r["error"]):Text(r["last_error"])):"";
        BtHelp.Text=pairing?"스마트폰에서 "+Text(r["alias"])+"를 선택한 뒤 등록 요청을 확인하세요.":
            Text(r["result"]) switch {
            "rejected"=>"등록 요청을 거절했습니다.", "timeout"=>"등록 시간이 만료됐습니다.",
            "cancelled"=>"등록을 취소했습니다.", "failed"=>"등록 실패 · Pi 상태를 확인하세요.",
            "bound"=>"스마트폰 등록을 완료했습니다.",
            _ when paired=>"연결이 끊기면 60초간 다시 시도합니다. 이후에는 스마트폰에서 등록 기기를 선택하세요.",
            _=>"등록을 시작한 뒤 90초 안에 스마트폰의 Bluetooth 목록에서 Pi를 선택하세요."};
        BtConnect.IsEnabled=active&&paired&&!connected&&!pairing&&!retrying;
        BtDisconnect.IsEnabled=active&&paired&&!pairing&&(connected||retrying);
        BtForget.IsEnabled=active&&peer!=""&&!pairing;
        BtPair.IsEnabled=active;
        BtPair.Tag=pairing?"pair/cancel":"pair/start";
        BtPair.Content=pairing?"등록 취소":"새 스마트폰 등록";
        RenderControllerMode(r);
        var req=r["request"] as JsonObject;
        BtOverlay.Visibility=req==null?Visibility.Collapsed:Visibility.Visible;
        if(req!=null){
            BtCandidate.Text=Text(req["name"])+"\n"+Text(req["address"]);
            BtNumber.Text=Text(req["number"]);
            BtPrompt.Text=req["number"]==null?"인증번호가 없습니다. 기기 정보를 확인하세요.":"스마트폰에 같은 번호가 표시되는지 확인하세요.";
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
                if(!Confirm(peer+" 등록과 Bluetooth 본딩을 해제할까요?"))return;
                body["address"]=peer;
            }
            if(action=="approve"||action=="reject"){
                var req=bluetooth["request"]!;
                if(action=="approve"&&peer!=""&&peer!=Text(req["address"])&&
                   !Confirm(peer+" 대신 새 스마트폰으로 입력을 보낼까요?"))return;
                body["replace"]=peer;
                body["accept"]=action=="approve";
                body["id"]=Text(req["id"]);
                action="pair/confirm";
            }
            await pi.Send("bluetooth/"+action,body);
            Notice.Text="Bluetooth 요청을 처리했습니다.";
        }
        catch(Exception ex){Notice.Text="Bluetooth · "+ex.Message;}
        finally{sendingBt=false;}
    }
}
