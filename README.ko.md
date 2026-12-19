<h1 align="center">Pi Sense</h1>

<p align="center"><a href="README.md">English</a> · <strong>한국어</strong> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a></p>

<p align="center">
  <strong>USB 키보드와 마우스로 Android 게임을 플레이하세요.</strong><br>
  Raspberry Pi가 키 입력과 마우스 움직임을 블루투스 게임패드 신호로 바꿔 줍니다.
</p>

<p align="center">
  <kbd>Raspberry Pi 4B</kbd>  <kbd>Bluetooth Classic HID</kbd>  <kbd>Android</kbd>  <kbd>Windows · .NET 8</kbd>
</p>

<p align="center">
  <a href="#빠른-시작">빠른 시작</a> ·
  <a href="#기본-키-배치">기본 키 배치</a> ·
  <a href="#windows-앱-설정">Windows 앱 설정</a> ·
  <a href="#명령어-모음">명령어 모음</a> ·
  <a href="#문제-해결">문제 해결</a>
</p>

![키보드와 마우스를 연결한 Raspberry Pi가 Android 스마트폰에 게임패드 입력을 보내는 모습](docs/images/hero.png)

**WASD로 이동하고 마우스로 시점을 돌립니다.** Android에서는 게임패드 입력을 지원하는 게임이나 테스트 앱을 사용하세요. 기본 설정으로 시작하려면 [Pi에 설치하고 스마트폰을 등록](#빠른-시작)하면 됩니다.

- **[버튼 매핑](#버튼-매핑-변경)** — 자주 쓰는 버튼에 키를 더 지정하거나 마우스 측면 버튼을 활용하세요.
- **[시점 조절](#스틱-및-감도-조절)** — 가로와 세로 감도를 따로 맞추고 마우스를 멈췄을 때 스틱이 중앙으로 돌아오는 시간을 조절하세요.
- **[게임 프리셋](#게임-프리셋)** — 게임별 매핑과 감도를 PC에 저장하세요. 게임을 바꿀 때 프리셋을 선택하고 **Pi에 기록**을 누르면 됩니다.

## 실행 구조

그림에서 **점선**은 설정을 기록하는 경로이고, **실선**은 게임을 조작할 때 입력이 전달되는 경로입니다.

![Windows 앱에서 Pi에 프로필을 저장하면 Pi가 USB 키보드와 마우스 입력을 게임패드 신호로 바꿔 Bluetooth로 Android에 전송합니다.](docs/images/architecture.svg)

| 단계 | 동작 | 처리 과정 |
| --- | --- | --- |
| 1 | 설정 편집 | Windows 앱에서 키 배치와 마우스 감도를 정합니다. |
| 2 | 설정 전송 | **Pi에 기록**을 누르면 앱이 같은 네트워크의 Pi에 HTTPS로 프로필을 보냅니다. |
| 3 | 저장 및 적용 | Pi Sense 서비스가 프로필을 저장하고 입력 변환에 적용합니다. |
| 4 | 입력 변환 | 기본 설정에서 Pi에 연결한 키보드의 **Space**를 누르면 **×** 버튼 신호가 만들어집니다. |
| 5 | 무선 전송 | Pi가 Bluetooth Classic HID로 버튼 신호를 등록된 스마트폰에 보냅니다. |
| 6 | 게임 조작 | Android에서 게임패드를 지원하는 게임이 **×** 버튼 입력을 받습니다. |

> [!TIP]
> **기본 설정으로 사용하려면 1~3단계를 건너뛰세요.** 직접 설정한 경우에도 Pi에 기록을 마치면 PC를 꺼도 됩니다. 다음 부팅부터 Pi가 저장된 프로필을 불러옵니다.

## 준비물과 연결

![Pi 4B의 USB 2.0 단자와 USB-C 전원 위치, 스마트폰과 설정용 PC의 연결 방식](docs/images/hardware-setup.svg)

| 준비물 | 연결 방법 |
| --- | --- |
| [Raspberry Pi 4 Model B](https://www.raspberrypi.com/products/raspberry-pi-4-model-b/) | 64비트 Raspberry Pi OS Lite에서 SSH와 인터넷 연결을 준비합니다. |
| 키보드와 마우스 | Pi의 검은색 USB 2.0 단자에 유선 장치 또는 2.4 GHz USB 수신기를 꽂습니다. Bluetooth 전용 입력 장치는 지원하지 않습니다. |
| 전원 | USB-C 전원 어댑터를 연결하고 Pi가 부팅될 때까지 기다립니다. |
| Android 스마트폰 | Bluetooth를 켜고 게임패드 테스트 앱을 엽니다. |
| Windows PC (선택) | 설정 앱을 쓸 때만 Pi와 같은 신뢰할 수 있는 네트워크에 연결합니다. |

> [!WARNING]
> 설치 과정에서 Pi의 Bluetooth 서비스가 재시작되고 기존 연결이 끊길 수 있습니다. 실행 중에는 Pi Sense가 선택한 키보드와 마우스를 독점합니다. **SSH 접속을 먼저 확인하세요.**

## 빠른 시작

### 1. Pi에 설치하기

PC 터미널에서 Pi에 접속합니다. `user`와 `raspberrypi.local`은 설정한 사용자 이름과 Pi의 호스트명 또는 IP 주소로 바꾸세요.

```sh
ssh user@raspberrypi.local
```

이제 **Pi의 SSH 터미널**에서 실행합니다. Git이 설치되어 있다면 첫 두 줄은 건너뛰어도 됩니다.

```sh
sudo apt update
sudo apt install -y git
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
bash scripts/check.sh
sudo bash scripts/install.sh
sudo pi-sense status
```

서비스가 `active (running)`이고 로그에 `SDP registered`가 보이면 스마트폰을 등록할 준비가 됐습니다. 처음에는 `bonded=False`여도 정상입니다.

### 2. 스마트폰 등록하기

Pi 터미널에서 등록을 시작합니다. 이미 [Windows 앱을 연결](#windows-앱-연결)했다면 **블루투스 → 새 스마트폰 등록**을 눌러도 됩니다.

```sh
sudo pi-sense pair
```

1. **90초 안에** Android의 Bluetooth 설정에서 새 기기를 검색하고 **Pi Sense**를 선택합니다.
2. 요청한 스마트폰이 맞는지 확인합니다. 번호가 표시되면 두 화면의 번호가 같은지 확인하세요.
3. 스마트폰에서 승인하고 Pi 터미널에 `yes`를 입력합니다. Windows 앱에서는 **등록**을 누릅니다. 한 곳에서만 승인하면 됩니다.

<details>
<summary>Windows 앱의 등록 승인 창 보기</summary>

![테스트 스마트폰에서 보낸 연결 요청과 번호 비교, 거절 및 등록 버튼](docs/images/pairing.png)

화면의 기기와 번호는 예시입니다. 스마트폰과 승인 창에 표시된 번호가 서로 다르면 **거절**을 누르세요.

</details>

### 3. 첫 입력 확인하기

```sh
sudo pi-sense status
```

`connected`가 `true`이고 `channels`에 두 채널이 표시되는지 확인합니다. Windows 앱에서는 **블루투스 → HID 채널 2 / 2**로 표시됩니다.

<p align="center">
  <img src="docs/images/bluetooth.png" width="720" alt="Windows 앱에서 새 스마트폰 등록 버튼과 연결된 테스트 기기의 HID 채널 2 / 2를 확인하는 위치">
</p>

*앱 이미지는 오프라인에서 렌더링한 예시입니다. Test phone은 테스트 기기이며 왼쪽 아래의 오프라인 표시는 설정 앱과 Pi 사이의 연결 상태입니다.*

Android 게임패드 테스트 앱에서 **W**를 눌러 왼쪽 스틱이 위로 움직이는지, **Space**를 눌러 × 버튼이 켜지는지 확인합니다. 마우스를 움직였다 멈추면 오른쪽 스틱이 중앙으로 돌아와야 합니다.

다음 부팅부터는 등록한 스마트폰에 자동으로 재연결합니다. 60초가 지나도 연결되지 않으면 Android의 등록된 기기 목록에서 **Pi Sense**를 누르세요.

## 기본 키 배치

![WASD와 전면 버튼의 위치, 마우스 좌우 클릭과 휠 클릭에 대응하는 게임패드 조작](docs/images/key-mapping.svg)

| 키보드·마우스 | 게임패드 |
| --- | --- |
| W / A / S / D | 왼쪽 스틱 위 / 왼쪽 / 아래 / 오른쪽 |
| 마우스 이동 또는 I / J / K / L | 오른쪽 스틱 |
| 방향키 | 방향 패드 |
| Space / C / R / E | × / ○ / □ / △ |
| 왼쪽 클릭 / 오른쪽 클릭 | R2 / L2 |
| 마우스 측면 버튼 `BTN_SIDE` / `BTN_EXTRA` | R1 / L1 |
| 왼쪽 Shift / 휠 클릭 | L3 / R3 |
| Esc / F2 | Options / Create |
| Tab / F1 / M | 터치패드 클릭 / PS / 음소거 |

[기본 FPS 프로필](pi/default.json) 기준입니다. 특수 버튼을 인식하는 범위는 스마트폰과 게임에 따라 달라집니다.

## Windows 앱 설정

### Windows 앱 연결

앱은 영어로 시작합니다. 첫 화면 **Connection & Status** 상단의 **Language**에서 **한국어**를 선택하면 Pi 연결 전에도 바로 적용됩니다. 다음 실행부터 이 PC에서 선택한 언어를 사용합니다.

1. Windows에 Git과 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)를 설치합니다. PowerShell에서 다음을 실행합니다. 이미 Windows에 저장소를 받았다면 해당 폴더에서 `dotnet` 명령부터 실행하세요.

   ```powershell
   git clone https://github.com/kaito-kw-lee/pi_sense.git
   cd pi_sense
   dotnet publish desktop -c Release -o dist/windows
   .\dist\windows\PiSense.exe
   ```

2. Pi 설치 마지막에 출력된 **PC 등록 코드**와 인증서 지문을 확인합니다. 코드는 5분간 한 번만 쓸 수 있습니다. 만료됐다면 **Pi 터미널**에서 다시 발급합니다.

   ```sh
   sudo pi-sense enroll
   ```

3. 앱의 **연결 및 상태**에서 Pi 호스트명 또는 IPv4 주소와 등록 코드를 입력하고 **연결하기**를 누릅니다. 인증서 지문이 Pi 터미널과 일치할 때만 승인하세요.

![Pi 호스트명과 일회용 등록 코드를 입력하는 연결 및 상태 화면](docs/images/connection.png)

다음부터는 같은 호스트명을 사용하고 코드 칸을 비워 둡니다. 다른 PC를 새로 등록하면 이전 PC의 인증이 해제됩니다. PC 등록 코드와 스마트폰 페어링 번호는 서로 다릅니다.

### 입력 장치 선택

키보드와 마우스가 한 대씩이면 **자동 선택**을 유지합니다. 여러 대라면 **입력 장치**에서 사용할 장치를 각각 지정합니다. 같은 모델을 여러 대 쓴다면 분리 후 원래 USB 포트에 다시 꽂으세요.

<details>
<summary>키보드와 마우스 선택 화면 보기</summary>

![입력 장치의 두 자동 선택 메뉴와 Pi에 연결된 USB 장치 목록](docs/images/devices.png)

</details>

### 게임 프리셋

**버튼 매핑 → 게임 프리셋**에서 **젠레스 존 제로**를 선택하세요. 버튼 매핑, 마우스 감도, 스틱·트리거 설정, 리포트 주기와 복귀 시간이 함께 바뀝니다. 현재 키보드와 마우스 장치 선택은 유지됩니다.

![버튼 매핑 화면에서 젠레스 존 제로를 선택한 모습](docs/images/mapping.png)

| 젠레스 존 제로 조작 | 키보드·마우스 | 패드 출력 |
|---|---|---|
| 이동 / 시점 | WASD / 마우스 이동 | 왼쪽 / 오른쪽 스틱 |
| 일반 공격 / 회피 | 좌클릭 / 우클릭 또는 왼쪽 Shift | □ / × |
| 특수 스킬 / 궁극기 / 캐릭터 특수 능력 | E / Q / R | △ / R2 / ○ |
| 다음 / 이전 캐릭터 | Space / C 또는 마우스 측면 버튼 두 개 | R1 / L1 |
| 타깃 고정 / 상호작용 | 휠 클릭 / F | R3 / × |

게임 내 패드 설정에 따라 실제 동작이 달라질 수 있습니다. F와 회피는 같은 × 버튼을 보내며 상황에 따른 동작은 게임이 결정합니다.

- **저장**을 누르면 선택한 프리셋을 같은 이름으로 덮어씁니다. **젠레스 존 제로**도 감도를 바꾼 뒤 바로 저장할 수 있습니다. **변경 취소**는 마지막으로 저장한 설정을 불러옵니다.
- 기본 제공 프리셋을 덮어쓰면 **사용자 수정됨**이 표시됩니다. **관리 → 기본값 복원**을 누르고 확인하면 PC에 저장한 수정본과 편집 중인 변경사항이 사라지고 앱에 내장된 설정으로 돌아갑니다.
- **새로 저장**은 현재 편집한 설정을 다른 이름으로 저장합니다. **관리**에서 저장된 프리셋을 복제하거나 내 프리셋의 이름을 바꾸고 삭제할 수 있습니다.
- 프리셋은 `%LOCALAPPDATA%\PiSense\Presets`에 저장됩니다. **Pi에 기록**을 누르면 편집 중인 설정 하나가 Pi에 적용됩니다. PC에 변경사항을 남기려면 별도로 프리셋을 저장하세요.
- 기존 FPS 설정은 **프로필 → 기본값 불러오기**로 불러올 수 있습니다. [전체 프로필 파일](#프로필-저장과-적용)에는 장치 선택도 포함됩니다.

### 버튼 매핑 변경

예를 들어 기본 FPS 설정에서 × 버튼을 Space 외에 다른 키로도 누르고 싶다면 다음 순서로 지정합니다.

1. 패드 그림에서 **×**를 누르거나 출력 목록에서 **CROSS**를 선택합니다.
2. **등록된 입력**에서 회색 키를 누르면 상단 편집 영역에 입력이 선택됩니다. 또는 **감지**를 누르고 **Pi에 연결된 키보드**에서 키를 누릅니다.
3. **지정**을 누르고 해당 키가 초록색으로 바뀌었는지 확인합니다. 키 위에 마우스를 올리면 연결된 게임패드 동작이 표시됩니다.
4. Space를 더 이상 사용하지 않으려면 초록색 **Space**를 누르고 메뉴에서 **삭제**를 선택합니다. 다른 동작을 연결하려면 **변경**을 선택한 뒤 새 동작을 지정합니다.
5. 마지막에 **Pi에 기록**을 누릅니다.

한 키를 다른 버튼에 다시 지정하면 기존 연결이 교체됩니다. 여러 키를 같은 버튼에 지정할 수 있습니다.

### 스틱 및 감도 조절

![오른쪽 스틱과 원형 스킵, X축과 Y축 감도, 리포트 주기와 복귀 시간 설정](docs/images/sensitivity.png)

| 설정 | 시작값 | 조절 방법 |
| --- | --- | --- |
| 마우스 이동 | 오른쪽 스틱 | 시점 이동에 사용할 스틱을 고릅니다. |
| X축 / Y축 감도 | 3.00 / 3.00 | 시점이 너무 빠르면 해당 축의 감도를 낮춥니다. |
| 데드존 | 원형 스킵, 20 | 작은 움직임이 무시되면 크기를 조금씩 조절합니다. |
| 첫 이동부터 감도 적용 | 켜짐 | 데드존 보정 시 매 리포트의 첫 1카운트에도 감도를 적용합니다. |
| 리포트 주기 | 4 ms | 2 ms를 시험할 때는 전송 누락과 이동 중 끊김을 확인하세요. |
| 복귀 방식 | 즉시 복귀 | 입력이 없는 첫 주기에 마우스 출력을 지웁니다. 최대 기울기를 넘는 이동량은 다음 주기로 넘기지 않습니다. |
| 복귀 시간 | 시간 지정 시 8 ms | 전송 주기보다 길게 설정합니다. 125 Hz 마우스 등에서 이동 중 끊김이 느껴지면 **시간 지정**과 10 ms를 시험하세요. |

**기존 설정을 사용한다면** Pi 서비스와 Windows 앱을 함께 업데이트하세요. 이전 프로필과 사용자 프리셋은 기존 동작을 유지합니다. **첫 이동부터 감도 적용**을 켜고 **즉시 복귀**를 선택한 뒤 **Pi에 기록**을 누르세요. PC 프리셋에도 적용하려면 프리셋을 저장하세요.

**게임 화면이 여전히 느리다면** 같은 게임에서 키 하나를 `RS_RIGHT`에 지정하고 스틱 기울기를 128로 설정하세요. 키를 누르고 있을 때와 마우스를 오른쪽으로 빠르게 움직일 때의 회전 속도를 비교하세요. 둘 다 느리면 게임 내 컨트롤러 시점 감도를 높여 보세요. 스틱이 끝까지 기울어진 상태에서는 Pi의 감도를 더 높여도 회전 속도가 증가하지 않습니다.

### 프로필 저장과 적용

![게임별 프로필 파일 저장, 이전 버전 복구, 하단의 Pi에 기록 버튼](docs/images/profile.png)

- **다른 이름으로 저장**은 현재 설정을 PC에 파일로 보관합니다. 다른 게임의 설정은 **파일 열기**로 불러옵니다.
- **Pi에 기록**은 현재 설정을 Pi에 적용합니다. 저장 완료와 버전 증가를 확인한 뒤 PC를 꺼도 됩니다. 키 매핑과 감도 변경에는 재페어링이 필요 없습니다.
- 기록 중 연결이 끊기면 다시 연결한 뒤 **Pi에서 읽기**로 실제 버전을 확인합니다. 직전 설정으로 되돌리려면 **이전 버전 복구**를 누릅니다.

## DualSense 모드

Windows 앱의 **블루투스 → 컨트롤러 모드**에서 Generic HID와 DualSense를 전환합니다. 기존 설치는 새 Windows 앱과 함께 Pi의 최신 소스 폴더에서 `sudo bash scripts/install.sh --update`를 한 번 실행하세요.

1. **DualSense → 모드 변경**을 누릅니다. 등록된 스마트폰이 있다면 기기명과 주소를 확인하고 **등록 해제 및 모드 변경**을 누르세요. Pi에서 해당 스마트폰 등록이 삭제됩니다.
2. Bluetooth와 Pi Sense 서비스가 재시작됩니다. 앱이 기존 인증 정보로 최대 45초간 재연결을 시도합니다. 전환 중에도 매핑과 프리셋은 유지됩니다.
3. 적용 완료 후 Android Bluetooth 설정에서 기존 **Pi Sense** 등록을 삭제합니다. 준비되면 앱에서 **새 스마트폰 등록**을 누릅니다. 이때부터 90초 안에 Android에서 **Wireless Controller**를 선택하고 인증번호를 확인하세요.
4. Generic HID로 돌아갈 때는 **Wireless Controller** 등록을 지우고 **Pi Sense**로 다시 등록합니다. 앱의 현재 모드, HID 채널 2/2와 게임 입력을 확인하세요. 실제 DualSense 호환성은 기기와 게임에 따라 달라질 수 있습니다.

모드 변경에 실패하면 Pi가 이전 설정 복구를 시도합니다. 이미 삭제된 스마트폰 등록은 복원되지 않습니다. 재연결이 안 되면 [설치 및 복구 안내](docs/SETUP_KO.md)를 확인하세요.

**SSH로 직접 변경할 경우** 아래 순서를 따르세요.

1. Android Bluetooth 설정에서 기존 게임패드 등록을 해제합니다.
2. Pi에서 다음 명령을 순서대로 실행합니다. `forget`이 표시하는 기기 주소를 확인하고 `yes`로 승인합니다.

   ```sh
   sudo pi-sense forget
   sudo pi-sense mode dualsense
   sudo pi-sense pair
   ```

3. Android에서 **Wireless Controller**를 선택해 등록하고 스틱, 트리거, 버튼을 확인합니다. 기본 모드로 돌아가려면 같은 순서에서 두 번째 명령을 `sudo pi-sense mode generic`으로 바꿉니다.

## 명령어 모음

Pi에 SSH로 접속한 뒤 실행합니다.

| 할 일 | 명령어 |
| --- | --- |
| 연결 상태와 최근 로그 확인 | `sudo pi-sense status` |
| Windows 앱 등록 코드 발급 | `sudo pi-sense enroll` |
| 스마트폰 등록 또는 교체 | `sudo pi-sense pair` |
| 60초 동안 재연결 시도 | `sudo pi-sense connect` |
| 연결 해제 및 자동 재시도 중지 | `sudo pi-sense disconnect` |
| 등록 대상 확인 후 해제 | `sudo pi-sense forget` |
| 테스트 입력 전송 후 Enter로 종료 | `sudo pi-sense demo` |
| Pi에서 키보드·마우스 직접 사용 | `sudo systemctl stop pi-sense` |
| 입력 전송 재개 | `sudo systemctl start pi-sense` |

## 문제 해결

<details>
<summary>Android에서 Pi Sense가 보이지 않아요.</summary>

등록된 스마트폰이라면 새 기기 검색 대신 기존 기기 목록을 확인합니다. 새 스마트폰은 `sudo pi-sense pair` 실행 후 90초 이내에 검색하세요. DualSense 모드에서는 **Wireless Controller**로 표시됩니다. 기기를 교체하면 새로 선택한 한 대에만 입력을 보냅니다.

</details>

<details>
<summary>연결은 됐는데 게임에서 입력이 없어요.</summary>

1. `sudo pi-sense status`로 HID 채널이 두 개 모두 열렸는지 확인합니다.
2. Android에서 게임패드 테스트 앱을 열고 Pi 터미널에서 `sudo pi-sense demo`를 실행합니다. 재연결 후 × 버튼과 오른쪽 스틱이 차례로 움직이면 Enter로 종료합니다. 데모 중에는 실제 USB 입력이 전달되지 않습니다.
3. 데모만 동작한다면 **입력 장치**에서 선택한 장치와 USB 수신기 모드를 확인합니다. 테스트 앱에서 실제 키 입력까지 동작한다면 게임의 컨트롤러 지원과 설정을 확인합니다.

</details>

<details>
<summary>Windows 앱이 Pi에 연결되지 않아요.</summary>

Pi에서 `hostname -I`로 확인한 LAN IPv4 주소를 사용해 보세요. 두 장치가 같은 네트워크인지, Pi 서비스가 실행 중인지, 방화벽에서 설정 PC의 TCP 8743 연결이 허용되는지 확인합니다. 공유기에서 포트 포워딩을 설정하지 마세요.

</details>

<details>
<summary>기존 설치를 업데이트하거나 원래 Bluetooth 설정으로 돌아가고 싶어요.</summary>

Git으로 설치했다면 Pi의 저장소 폴더에서 실행합니다. `--update`는 OS 패키지 설치를 건너뛰므로 최초 설치에는 사용하지 않습니다.

```sh
git pull --ff-only
sudo bash scripts/install.sh --update
sudo pi-sense status
```

Pi Sense 자동 시작을 끄고 기존 Bluetooth 서비스 설정을 복원하려면 `sudo pi-sense disable`을 실행합니다. 프로필과 페어링 기록은 유지됩니다.

</details>

## 개발자 문서

[설치와 복구 상세 가이드](docs/SETUP_KO.md) · [실기기 검증 기록과 미확인 항목](docs/VERIFICATION.md) · [구현과 인수 계획](IMPLEMENTATION_PLAN.md)

<details>
<summary>구성 요소와 로컬 테스트 명령</summary>

[입력 변환 코어](core/src/lib.rs)는 Rust로 스틱 값을 계산하고 HID 리포트를 만듭니다. [Pi 서비스](pi)는 USB 장치, Bluetooth 연결, 프로필과 관리 API를 담당합니다. [Windows 앱](desktop)은 .NET 8 WPF로 작성했습니다.

Windows에서 전체 테스트를 실행하려면 .NET 8 SDK, MSVC 빌드 도구와 Rust, Python 3.11 이상, OpenSSL CLI가 필요합니다.

```powershell
dotnet publish desktop -c Release -o dist/windows
dotnet run --project desktop -c Debug -- --render-test .tools/screens
cargo test --manifest-path core/Cargo.toml --offline
cargo build --manifest-path core/Cargo.toml --release --offline
python -B -m unittest discover -s tests -v
python -B tests/windows_client.py
```

Windows 통신 테스트는 로컬 TCP 8743을 잠시 사용합니다. Pi에서는 `dbus-run-session -- python3 -B tests/agent_bus.py`로 페어링 에이전트를 확인합니다.

</details>
