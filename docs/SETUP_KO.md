# Pi 설치와 사용

## 1. 직접 준비할 것

- 현재 장비는 Raspberry Pi 4 Model B Rev 1.5, Debian 13.6 arm64, BlueZ 5.82다. 기존 OS와 SSH를 사용할 수 있다. SD 카드를 다시 쓸 필요가 없다.
- Pi에 전원을 연결하고, 유선 USB 키보드·마우스 또는 2.4GHz 전용 USB 수신기를 꽂는다. 검은색 USB 2.0 포트 두 개부터 사용해 본다. 무선 장치가 수신기 모드인지 확인한다.
- Pi의 내장 Bluetooth는 스마트폰 연결에 사용한다. Bluetooth로만 연결되는 키보드와 마우스는 이번 구성에서 지원하지 않는다.
- Android의 Bluetooth를 켜고 게임패드 입력을 확인할 앱과 실제 대상 게임을 준비한다. [Sony가 안내한 정품 패드 호환 기준](https://www.playstation.com/ko-kr/support/hardware/pair-dualsense-controller-bluetooth/)은 Android 12 이상이다. 실제 앱에서 듀얼센스 전용 버튼이 전달되는지는 별도로 확인한다.
- 최초 설치 때 Pi는 Debian 패키지를 받을 인터넷 연결이 필요하다. Windows 앱으로 설정할 때는 두 장치가 같은 신뢰할 수 있는 LAN에 있어야 한다.
- OS 패키지가 설치된 PC에서는 [PiSense.exe](../dist/windows/PiSense.exe)를 실행한다. 다른 PC에는 [배포 ZIP](../dist/PiSense-Windows.zip)을 통째로 풀고 .NET 8 Desktop Runtime x64를 준비한다.

## 2. 설치

새로 설치하거나 기존 Pi를 업데이트할 때는 먼저 Windows 프로젝트 폴더에서 최신 배포 파일을 복사한다. 호스트 이름과 계정은 해당 Pi 환경에 맞게 바꾼다.

```powershell
scp .\dist\pi-sense.tar.gz lkw@tzspec-pi.local:~/
ssh lkw@tzspec-pi.local "mkdir -p ~/pi-sense && tar -xzf ~/pi-sense.tar.gz -C ~/pi-sense"
```

기존 설치는 다음 명령으로 업데이트한다. 프로필, 인증 정보와 스마트폰 등록은 유지된다.

```powershell
ssh -t lkw@tzspec-pi.local "cd ~/pi-sense && sudo bash scripts/install.sh --update"
```

처음 설치하는 경우 아래 명령을 실행한다. 첫 줄 이후는 SSH로 접속한 Pi 터미널에서 실행한다.

```sh
ssh lkw@tzspec-pi.local
cd ~/pi-sense
bash scripts/check.sh
sudo bash scripts/install.sh
sudo pi-sense status
```

설치는 패키지 설치, Rust 빌드와 자체 시험을 거쳐 `/opt/pi-sense`에 실행 파일을 둔다. `pisense` 전용 계정으로 systemd 서비스를 시작한다. 프로필과 스마트폰 주소는 `/var/lib/pi-sense`, 인증서와 기기 모드는 `/etc/pi-sense`에 보관한다.

**설치가 바꾸는 부분**

- 로컬 전용 `pi-sense-mode.socket`을 활성화한다. 모드 변경 요청 시에만 systemd가 관리자 권한의 전환 서비스를 실행한다. 추가 네트워크 포트는 열지 않는다.
- Bluetooth 소프트웨어 차단을 해제하고 bluetoothd를 재시작한다. 기존 Bluetooth 연결이 중단될 수 있다. 원래 `/etc/bluetooth/main.conf`는 유지하고 별도 설정 사본과 `80-pi-sense.conf` 드롭인을 사용한다. [BlueZ input 서버](https://github.com/bluez/bluez/blob/master/profiles/input/server.c)가 사용하는 채널을 직접 열기 위해 input 플러그인을 비활성화한다.
- 선택한 USB 입력을 독점하므로 Pi의 로컬 콘솔에서 입력이 안 될 수 있다. SSH로 관리하고, 잠시 반환하려면 `sudo systemctl stop pi-sense`를 사용한다. 이후 `sudo systemctl start pi-sense`로 재개한다.
- 관리 API는 TCP 8743에서 HTTPS로 수신한다. 공유기 포트 포워딩은 설정하지 않는다. 필요하면 LAN 방화벽에서 설정 PC만 허용한다. 원본 키를 상시 저장하지 않는다. 앱에서 감지를 누른 경우에만 최대 8초 동안 다음 키나 버튼 이름 한 개를 요청한다.
- 서비스 상태가 `active (running)`인지, 로그에 `SDP registered`가 보이고 `Cannot listen on PSM`이 반복되지 않는지 확인한다. 스마트폰을 등록하기 전에는 `bonded=False`가 정상이다.

## 3. 스마트폰 등록과 재연결

**이미 등록한 스마트폰은 다시 페어링할 필요가 없다.** v1.1 첫 실행 시 기존 기기 주소를 `/var/lib/pi-sense/peer`로 이전한다. 등록을 해제하면 이전 주소가 자동 복원되지 않는다.

1. 5절에 따라 인증한 Windows 앱의 **블루투스 → 새 스마트폰 등록**을 누르거나 Pi에서 `sudo pi-sense pair`를 실행한다. 둘 중 하나로 시작하면 된다.
2. 90초 안에 Android의 Bluetooth 목록에서 **Pi Sense**를 선택한다. DualSense 모드일 때는 **Wireless Controller**로 보인다. Android에 기존 이름이 캐시되어 있으면 tzspec-pi로 보일 수 있다. SSH 주소는 바뀌지 않는다.
3. 이름과 인증번호가 맞으면 스마트폰과 Windows 승인 창에서 등록한다. 터미널에서도 `yes`로 승인하거나 `no`로 거절할 수 있다. 번호가 없다면 본인이 요청한 기기인지 확인한다. 기존 대상이 있으면 교체 확인을 거친다. 먼저 처리된 응답만 유효하다.
4. 본딩을 확인하면 Pi가 기기 주소를 저장하고 등록 창을 닫는다. 수동 MAC 입력이나 90초 대기는 필요 없다. 앱이 종료되면 남은 시간 안에 터미널에서 `sudo pi-sense pair`로 대기 중인 요청에 참여할 수 있다. 승인 전 취소·거절·만료 시 기존 대상은 유지된다.
5. `sudo pi-sense status` 또는 앱에서 HID 채널 2/2를 확인한다. 등록이 끝나면 검색·신규 페어링은 꺼지고 기존 기기의 연결 요청은 허용한다.

부팅·신규 등록·통신 단절 시 즉시 자동 재연결을 시작한다. 재시도 간격은 3초, 5초, 이후 10초이며 60초가 지나면 스마트폰에서 등록된 기기를 누를 때까지 대기한다. 폰에서 직접 끊어도 재시도할 수 있다. 자동 재시도를 중지하려면 앱 또는 Pi의 연결 해제 명령을 쓴다.

| Windows 앱 | Pi 명령 | 동작 |
| --- | --- | --- |
| 다시 연결 | `sudo pi-sense connect` | 60초 재시도 시작 |
| 연결 해제 | `sudo pi-sense disconnect` | HID 채널 종료, 등록 유지, 수신 대기 |
| 등록 해제 | `sudo pi-sense forget` | 확인 후 현재 기기의 Pi 측 본딩과 대상 주소 삭제 |
| 등록 취소 | `pair` 중 Ctrl+C | 승인 전 요청 취소 |
| 기기 수동 복구 | `sudo pi-sense bind AA:BB:CC:DD:EE:FF` | 예시 주소를 이미 본딩된 스마트폰 주소로 교체 |

기기 교체 시 이전 대상의 BlueZ 본딩은 유지되며 Pi Sense는 현재 지정한 한 대에만 입력을 보낸다.

Android의 게임패드 테스트 화면에서 `sudo pi-sense demo`를 실행하면 재연결 후 중립 → × → 해제 → 오른쪽 스틱 이동 → 중립을 한 번 출력한다. 끝나면 Pi 터미널에서 Enter를 눌러 정상 모드로 돌아간다. 데모 중에는 실제 키보드·마우스 입력을 게임에 전달하지 않는다.

## 4. DualSense 모드로 변경

기존 Pi는 2절의 업데이트 절차를 한 번 실행하고 Windows 앱도 함께 업데이트한다. 컨트롤러 모드는 Pi 전체에 적용되고 재부팅 후에도 유지된다. 게임 프리셋을 바꿔도 모드는 바뀌지 않는다.

1. Windows 앱의 **블루투스 → 컨트롤러 모드**에서 DualSense를 선택하고 **모드 변경**을 누른다.
2. 스마트폰이 등록되어 있다면 기기명과 주소를 확인하고 **등록 해제 및 모드 변경**을 한 번 누른다. Pi에서 이 스마트폰의 등록 정보가 삭제되고 Bluetooth와 Pi Sense 서비스가 재시작된다. 현재 편집 중인 매핑과 감도는 유지된다.
3. Windows 앱이 Pi에 다시 연결되고 현재 모드가 DualSense로 표시되면 Android Bluetooth 설정에서 기존 **Pi Sense** 등록을 삭제한다.
4. 준비되면 **새 스마트폰 등록**을 누른다. 자동으로 등록을 시작하지 않는다. 90초 안에 **Wireless Controller**를 선택하고 번호를 확인해 승인한다. Generic HID로 복귀할 때는 **Wireless Controller** 등록을 삭제하고 **Pi Sense**를 선택한다.

**문제가 생긴 경우**

- 전환 버튼이 비활성화되면 Pi 연결과 등록 진행 상태를 확인한다. 업데이트 후에도 지원 안내가 나오면 Pi에서 `sudo systemctl status pi-sense-mode.socket`을 확인한다.
- 앱은 2초 간격으로 최대 45초 동안 재연결을 시도한다. 시간이 초과되면 **연결 및 상태**에서 다시 연결해 실제 모드를 확인한다. 기존 설정을 편집 중이라면 덮어쓰지 않고 유지한다.
- 전환 실패 시 이전 모드로 복구를 시도한다. 이미 삭제된 페어링은 다시 등록해야 한다. 앱에 연결할 수 없다면 `sudo pi-sense status`와 `sudo journalctl -u 'pi-sense-mode@*' -n 50 --no-pager`를 확인한다. 작업 종료 후 필요하면 `sudo pi-sense mode generic` 또는 `sudo pi-sense mode dualsense`로 이전 모드를 복구한다.

**SSH로 직접 전환할 경우** Android에서 기존 기기 등록을 삭제한 뒤 아래 명령을 실행한다. Pi의 등록 해제 확인 창에서도 대상 기기를 확인한다.

```sh
sudo pi-sense forget
sudo pi-sense mode dualsense
sudo pi-sense pair
```

3절과 같이 번호를 확인하고 승인한다. 이 모드에서는 DualSense 장치 식별 값과 기본·확장 입력을 사용한다. 표시 이름만으로 판정하지 않는다. 앱에서 확장 리포트 0x31 전환 여부, 스틱 두 개, 트리거 두 개, 각 버튼, 게임 동작을 확인한다. Android가 기본 리포트만 사용할 수도 있다.

돌아가려면 같은 절차에서 `sudo pi-sense mode generic`을 사용한다. **일반 매핑·감도 변경은 재페어링이 필요 없다.**

## 5. Windows에서 프로필 기록

1. Pi에서 `sudo pi-sense enroll`을 실행한다. 인증서의 SHA-256 지문과 5분간 유효한 일회용 코드가 나온다. 등록 코드는 채팅이나 로그로 공유하지 않는다.
2. Windows에서 PiSense.exe를 열고 호스트에 `tzspec-pi.local` 또는 Pi의 LAN IPv4를 입력한다. 등록 코드를 넣고 연결하기를 누른다. 창에 표시된 지문이 터미널과 일치할 때만 승인한다. 다음 연결 때는 같은 호스트 이름을 사용하고 코드 칸을 비워 둔다. 다른 PC를 새로 등록하면 이전 토큰은 폐기된다.
3. **입력 장치**에서 자동 선택 결과를 확인한다. 장치가 여러 대면 개별 지정한다. 일련번호가 없는 동일 제품은 같은 USB 포트에 다시 꽂는다.
4. **버튼 매핑 → 게임 프리셋**에서 **젠레스 존 제로** 또는 저장한 프리셋을 선택한다. 키보드와 마우스 장치는 그대로 유지된다. 개별 키를 바꾸려면 패드 도식 또는 목록으로 출력을 선택한다. 입력을 선택하거나 감지 버튼을 누르고 Pi의 키를 누른 뒤 지정을 누른다. 한 키를 다시 지정하면 기존 대상이 교체된다. 같은 출력에는 여러 키를 지정할 수 있다. 매핑 옆 ×로 제거한다.
5. **스틱 및 감도**의 시작값은 4ms 전송, 즉시 복귀, 원형 스킵 20, 감도 3이다. 기존 프로필은 업데이트 후에도 동작이 유지된다. 새 방식을 쓰려면 **첫 이동부터 감도 적용**을 켜고 **즉시 복귀**를 선택한 뒤 **Pi에 기록**을 누른다. 125Hz 마우스에서 이동이 끊기면 **시간 지정**과 10ms 복귀를 시험한다.
6. **버튼 매핑 → 저장**을 누르면 기본 제공 프리셋도 같은 이름으로 덮어쓴다. **변경 취소**는 마지막 저장값을 불러온다. **관리 → 기본값 복원**은 기본 제공 프리셋의 수정본과 편집 중인 변경사항을 버리고 앱에 내장된 설정으로 되돌린다.
   - 다른 이름으로 보관하려면 **새로 저장**을 누른다. **관리**에서 프리셋을 복제하거나 내 프리셋의 이름을 바꾸고 삭제할 수 있다.
   - PC 저장 위치는 `%LOCALAPPDATA%\PiSense\Presets`다. 장치 선택을 포함한 전체 설정은 **프로필**에서 파일로 저장한다.
7. **Pi에 기록**을 누른 뒤 저장 및 적용 완료와 버전 증가를 확인한다. 이후 설정 앱과 PC를 꺼도 된다. 게임을 바꿀 때는 프리셋을 선택하고 다시 **Pi에 기록**을 누른다. 장치 선택 변경은 USB 재탐색 후 반영된다.
7. 기록 도중 통신이 끊기면 다시 연결하고 **Pi에서 읽기**로 실제 버전을 확인한다. 직전 정상본으로 돌아갈 때는 **이전 버전 복구**를 누른다.

## 6. PC 없는 최종 시험

- 기본과 다른 키 하나를 기록한 다음 PC와 관리 네트워크를 끈 상태에서 조작한다. SSH로 종료할 경우 네트워크를 끄기 전에 `sudo systemctl poweroff`를 실행한다. 종료가 끝난 뒤 전원을 다시 연결한다.
- PC 없이 Pi가 부팅되고 스마트폰이 연결되는지 확인한다. Android 설정에서 직접 연결을 눌러야 하는 경우도 구분해 둔다. 새 키가 그대로 작동해야 한다.
- 장치 없이 부팅해 키보드와 마우스를 하나씩 꽂아 보고, 버튼을 누른 채 USB를 뺐다가 다시 꽂는다. 다른 장치가 계속 동작하고 입력 고착이 없어야 한다. 2.4GHz 수신기를 남기고 장치 전원만 끄는 동작도 별도로 확인한다.
- 연결 해제·재연결 10회, 30분 연속 조작을 시험한다. Android 앱과 실제 게임에서 각각 확인한다. 테스트 결과 양식은 [검증 기록](VERIFICATION.md)에 있다.

## 7. 진단과 복구

| 증상 | 조치 |
| --- | --- |
| Bluetooth가 off-blocked | `sudo rfkill list` 확인 후 `sudo rfkill unblock bluetooth`, `sudo systemctl restart pi-sense`. 하드웨어 차단도 확인한다. |
| 스마트폰에서 검색되지 않음 | 페어링 창을 다시 열고 `bluetoothctl show`의 Powered, Discoverable, Alias와 HID UUID를 확인한다. |
| PSM 주소 사용 중 | `systemctl show bluetooth -p ExecStart`에서 input 비활성화를 확인한다. 다른 HID 프로그램과 중복 실행하지 않는다. |
| 페어링되지만 조작 불가 | `sudo pi-sense status`, 스마트폰 주소, 두 채널 상태, 게임의 패드 지원 여부를 순서대로 확인한다. 모드 변경 후에는 기존 등록을 삭제하고 다시 페어링한다. |
| 입력 장치가 보이지 않음 | `lsusb`, `ls -l /dev/input/by-id`, `sudo journalctl -u pi-sense -n 50`을 확인한다. 다른 프로그램이 독점한 장치는 먼저 해제한다. |
| USB 분리 후 눌림 지속 | 무선 수신기까지 분리한다. 필요하면 `sudo systemctl restart pi-sense`를 실행한다. 일부 수신기는 무선 장치의 전원 꺼짐을 알리지 않는다. |
| PC 연결 실패 | Pi에서 `hostname -I`로 LAN IPv4를 확인하고 게스트 네트워크의 단말 격리와 TCP 8743 차단 여부를 확인한다. 재등록 시 새 지문을 대조한다. |
| 설정 API 장애 | `sudo journalctl -u pi-sense -f`에서 인증서·포트 오류를 확인한다. 서비스의 입력 루프는 API를 기다리지 않는다. |

기존에 설치했다면 최신 소스가 있는 폴더에서 `sudo bash scripts/install.sh --update`로 업데이트한다. 현재 장비의 v1.1 소스 위치는 `~/pi-sense-v11`이다. 기존 프로필과 등록 정보를 유지한다.

기존 Bluetooth 구성으로 돌아가려면 `sudo pi-sense disable`을 실행한다. Pi Sense를 중지하고 자동 실행과 전용 Bluetooth 드롭인을 해제한다. 저장한 프로필, 인증서, 패키지, 폰 본딩은 유지한다. 이 Pi의 초기 Bluetooth 소프트웨어 차단 상태까지 복원하려면 추가로 `sudo rfkill block bluetooth`를 실행한다.
