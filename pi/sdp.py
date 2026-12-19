"""Classic HID SDP records. HIDP headers are outside report lengths."""
HID_UUID = "00001124-0000-1000-8000-00805f9b34fb"
# X/Y/Z/Rz, hat with null, buttons, triggers (Brake / Accelerator).
AXES = "05010905a10185010930093109320935150026ff00750895048102"
HAT = "0939150025073500463b016514750495018142650035004500"
BUTTONS = "05091901290f150025017501950f8102750195058103"
TRIGGERS = "050209c509c4150026ff00750895028102"
GENERIC = AXES + HAT + BUTTONS + TRIGGERS + "c0"
# The compact mode has 14 buttons and 6 counter bits. Extended packets are vendor-defined.
DUAL = (AXES + HAT + "05091901290e150025017501950e8102750195068103"
        "050109330934150026ff00750895028102"
        "0600ff85310901954d81020902954d9102"
        "850509039528b102850909049513b10285200905953fb102c0")


def record(dual):
    desc = DUAL if dual else GENERIC
    name = "Wireless Controller" if dual else "Pi Sense Gamepad"
    return f"""<record>
    <attribute id="0x0001"><sequence><uuid value="0x1124"/></sequence></attribute>
    <attribute id="0x0004"><sequence>
      <sequence><uuid value="0x0100"/><uint16 value="0x0011"/></sequence>
      <sequence><uuid value="0x0011"/></sequence></sequence></attribute>
    <attribute id="0x0005"><sequence><uuid value="0x1002"/></sequence></attribute>
    <attribute id="0x0006"><sequence><uint16 value="0x656e"/><uint16 value="0x006a"/><uint16 value="0x0100"/></sequence></attribute>
    <attribute id="0x0009"><sequence><sequence><uuid value="0x1124"/><uint16 value="0x0101"/></sequence></sequence></attribute>
    <attribute id="0x000d"><sequence><sequence>
      <sequence><uuid value="0x0100"/><uint16 value="0x0013"/></sequence>
      <sequence><uuid value="0x0011"/></sequence></sequence></sequence></attribute>
    <attribute id="0x0100"><text value="{name}"/></attribute>
    <attribute id="0x0101"><text value="Gamepad"/></attribute>
    <attribute id="0x0102"><text value="Pi Sense"/></attribute>
    <attribute id="0x0200"><uint16 value="0x0100"/></attribute>
    <attribute id="0x0201"><uint16 value="0x0111"/></attribute>
    <attribute id="0x0202"><uint8 value="0x08"/></attribute>
    <attribute id="0x0203"><uint8 value="0x00"/></attribute>
    <attribute id="0x0204"><boolean value="true"/></attribute>
    <attribute id="0x0205"><boolean value="true"/></attribute>
    <attribute id="0x0206"><sequence><sequence><uint8 value="0x22"/>
      <text encoding="hex" value="{desc}"/></sequence></sequence></attribute>
    <attribute id="0x0207"><sequence><sequence><uint16 value="0x0409"/><uint16 value="0x0100"/></sequence></sequence></attribute>
    <attribute id="0x0208"><boolean value="false"/></attribute>
    <attribute id="0x0209"><boolean value="true"/></attribute>
    <attribute id="0x020a"><boolean value="true"/></attribute>
    <attribute id="0x020b"><uint16 value="0x0101"/></attribute>
    <attribute id="0x020c"><uint16 value="0x0c80"/></attribute>
    <attribute id="0x020d"><boolean value="true"/></attribute>
    <attribute id="0x020e"><boolean value="false"/></attribute>
    </record>"""
