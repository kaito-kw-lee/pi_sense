# Pi Sense

Pi 4B의 USB 키보드·마우스 입력을 Android로 전달하는 Bluetooth Classic HID 브리지다. Windows는 설정할 때 사용한다. Pi에 기록한 프로필은 전원을 껐다 켜도 유지되도록 설계했다.

- [Pi 설치와 페어링, 원상복구](docs/SETUP_KO.md)
- [구현 범위와 장치 검증 기록](docs/VERIFICATION.md)
- [설계 및 인수 기준](IMPLEMENTATION_PLAN.md)
- [Windows 앱 실행](dist/windows/PiSense.exe) · [Windows 배포 ZIP](dist/PiSense-Windows.zip) · [Pi 설치 소스](dist/pi-sense.tar.gz)

## 현재 장비에서 시작하기

```sh
ssh lkw@tzspec-pi.local
cd ~/pi-sense-v11
# 기존 서비스 업데이트가 필요할 때만 실행
sudo bash scripts/install.sh --update
sudo pi-sense status
```

현재 Pi에는 v1.1이 설치돼 있다. 처음 설치할 때는 `--update`를 빼고 실행한다. Windows 블루투스 화면이나 `sudo pi-sense pair`로 기기를 등록한다. 설치에는 관리자 암호가 필요하며 터미널에서만 입력한다. 설치하면 Pi의 내장 Bluetooth를 게임패드 용도로 전환한다. SSH에서 설정하기를 권장한다. 실행 중 선택한 USB 키보드·마우스는 Pi Sense가 독점 사용한다.

최초 모드는 범용 HID다. [가이드](docs/SETUP_KO.md)에 따라 스마트폰을 등록하고 입력을 확인한 다음 `sudo pi-sense mode dualsense`로 바꾼다. 전용 리포트 호환성은 스마트폰과 게임에서 검증해야 한다.

## 구조

| 경로 | 역할 |
| --- | --- |
| core/src/lib.rs | 외부 크레이트 없이 ARM64 공유 라이브러리로 빌드하는 Rust 계산·인코딩 코어 |
| pi/main.py, engine.py | 이벤트 루프, 단조 시계 기반 복귀, 버튼 상태, HIDP 처리 |
| pi/inputs.py | USB 장치 자동 선택, udev 감지, evdev 입력 수집 |
| pi/blue.py, sdp.py, links.py | BlueZ D-Bus 프로필 등록, 두 L2CAP 채널, 본딩 대상 재연결 |
| pi/config.py, api.py | 설정 검증, 복구, 버전 제어, HTTPS API |
| desktop | .NET 8 WPF 앱 |
| scripts, tests | Pi 설정과 배포, 자동 테스트, 합성 입력 벤치마크 |

## Windows에서 빌드

.NET 8 SDK, MSVC 빌드 도구와 Rust, Python 3.11 이상, OpenSSL CLI를 사용한다. Windows 앱만 빌드할 때는 .NET 8 SDK만 필요하다.

```powershell
dotnet publish desktop -c Release -o dist/windows
cargo test --manifest-path core/Cargo.toml --offline
cargo build --manifest-path core/Cargo.toml --release --offline
python -B -m unittest discover -s tests -v
python -B tests/windows_client.py
```

Pi에서는 `dbus-run-session -- python3 -B tests/agent_bus.py`로 독립적인 인증 에이전트 시험을 실행한다. Windows의 마지막 테스트는 로컬 127.0.0.1의 TCP 8743을 임시 사용한다. Pi의 실제 프로필과 페어링을 건드리지 않는다.

## 초기 조작

WASD는 왼쪽 스틱, 마우스는 오른쪽 스틱, 좌·우 클릭은 R2·L2다. Space/C/R/E는 ×/○/□/△, Shift와 휠 클릭은 L3/R3다. [기본 프로필](pi/default.json)에서 전체 매핑을 확인할 수 있다.
