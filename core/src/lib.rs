//! Deterministic mapping and wire format, with a small ABI for the Pi event loop.
#[repr(C)]
#[derive(Clone, Copy, Default, Debug)]
pub struct Vector {
    pub x: f64,
    pub y: f64,
}

impl Vector {
    fn limit(self) -> Self {
        let k = (self.x.hypot(self.y) / 128.).max(1.);
        Self {
            x: self.x / k,
            y: self.y / k,
        }
    }
    fn axes(self) -> [u8; 2] {
        let v = self.limit();
        [(128. + v.x).round() as u8, (128. + v.y).round() as u8]
    }
}

// High bit of the curve selector. Older callers skip one count at the deadzone.
const FIRST_COUNT: u8 = 0x80;

#[no_mangle]
pub extern "C" fn mouse(dx: i32, dy: i32, sx: f64, sy: f64, d: u8, mode: u8, tick: u8) -> Vector {
    let skip = if mode & FIRST_COUNT != 0 { 0. } else { 1. };
    let mode = mode & !FIRST_COUNT;
    let (x, y) = (dx as f64, dy as f64);
    let scale = 4. / tick.max(1) as f64;
    let r = x.hypot(y);
    if r == 0. {
        return Vector::default();
    }
    let axis = |a: f64, s: f64| {
        if a == 0. || s == 0. {
            return 0.;
        }
        let magnitude = if mode == 1 && d > 0 {
            d as f64 + (a.abs() - skip) * scale * s.abs()
        } else {
            a.abs() * scale * s.abs()
        };
        magnitude.copysign(a * s)
    };
    if mode == 2 && d > 0 {
        let radius = d as f64;
        let component =
            |a: f64, s: f64| a / r * (radius + (r - skip) * s.abs() * scale) * s.signum();
        Vector {
            x: component(x, sx),
            y: component(y, sy),
        }
        .limit()
    } else {
        Vector {
            x: axis(x, sx),
            y: axis(y, sy),
        }
    }
}

// bits 0..14 match the 3 DualSense button bytes after the hat nibble.
// bits 15..18 = U,R,D,L, then two groups of four for left and right stick.
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct State {
    pub axes: [u8; 4],
    pub triggers: [u8; 2],
    pub hat: u8,
    pub reserved: u8,
    pub buttons: u32,
}

#[no_mangle]
pub extern "C" fn gamepad(
    bits: u32,
    movement: Vector,
    target: u8,
    strength: u8,
    l2: u8,
    r2: u8,
) -> State {
    let dir = |offset: u32| {
        let b = |i: u32| ((bits >> (offset + i)) & 1) as i8;
        (b(1) - b(3), b(2) - b(0))
    };
    let hat = match dir(15) {
        (0, -1) => 0,
        (1, -1) => 1,
        (1, 0) => 2,
        (1, 1) => 3,
        (0, 1) => 4,
        (-1, 1) => 5,
        (-1, 0) => 6,
        (-1, -1) => 7,
        _ => 8,
    };
    let stick = |n: u8| {
        let (x, y) = dir(19 + 4 * (n - 1) as u32);
        let mut v = Vector {
            x: x as f64 * strength as f64,
            y: y as f64 * strength as f64,
        }
        .limit();
        if n == target {
            v.x += movement.x;
            v.y += movement.y;
            // Basic and per-axis mouse modes allow full independent axis range.
            if (x, y) == (0, 0) {
                return [(128. + v.x).round() as u8, (128. + v.y).round() as u8];
            }
        }
        v.axes()
    };
    let [lx, ly] = stick(1);
    let [rx, ry] = stick(2);
    let trig = |n: u32, full| if bits & (1u32 << n) != 0 { full } else { 0 };
    State {
        axes: [lx, ly, rx, ry],
        triggers: [trig(6, l2), trig(7, r2)],
        hat,
        reserved: 0,
        buttons: bits & 0x7fff,
    }
}

fn crc32(data: &[u8]) -> u32 {
    let mut crc = !0u32;
    for byte in data {
        crc ^= *byte as u32;
        for _ in 0..8 {
            crc = (crc >> 1) ^ (0xedb88320 & 0u32.wrapping_sub(crc & 1));
        }
    }
    !crc
}

/// # Safety
/// out points to a writable buffer of at least 79 bytes. Includes the HIDP byte.
#[no_mangle]
pub unsafe extern "C" fn report(
    s: State,
    mode: u8,
    seq: u8,
    timestamp: u32,
    out: *mut u8,
) -> usize {
    let packet = std::slice::from_raw_parts_mut(out, 79);
    packet.fill(0);
    packet[0] = 0xa1;
    let mut buttons = s.buttons;
    if mode == 0 {
        // Linux BTN_SOUTH/EAST/NORTH/WEST, shoulders, triggers, select/start/mode/thumbs.
        buttons = 0;
        for (i, dst) in [3, 0, 1, 4, 6, 7, 8, 9, 10, 11, 13, 14, 12, 2, 5]
            .iter()
            .enumerate()
        {
            buttons |= ((s.buttons >> i) & 1) << dst;
        }
    }
    if mode == 1 {
        buttons = (buttons & 0x3fff) | ((seq as u32 & 63) << 14);
    }
    let keys = ((buttons << 4) | s.hat as u32).to_le_bytes();
    if mode != 2 {
        packet[1] = 1;
        packet[2..6].copy_from_slice(&s.axes);
        packet[6..9].copy_from_slice(&keys[..3]);
        packet[9..11].copy_from_slice(&s.triggers);
        return 11;
    }
    packet[1] = 0x31;
    packet[2] = seq << 4;
    let body = &mut packet[3..75];
    body[..4].copy_from_slice(&s.axes);
    body[4..6].copy_from_slice(&s.triggers);
    body[6] = seq;
    body[7..11].copy_from_slice(&keys);
    body[25..27].copy_from_slice(&8192i16.to_le_bytes());
    body[27..31].copy_from_slice(&timestamp.to_le_bytes());
    body[32] = 0x80;
    body[36] = 0x80;
    body[52] = 0x0a;
    let checksum = crc32(&packet[..75]);
    packet[75..].copy_from_slice(&checksum.to_le_bytes());
    79
}

#[cfg(test)]
mod tests {
    use super::*;
    fn sample(x: i32, y: i32, mode: u8) -> State {
        gamepad(0, mouse(x, y, 3., 3., 20, mode, 4), 2, 128, 255, 255)
    }
    #[test]
    fn reference_values() {
        for (x, linear, skip) in [
            (-1, 125, 108),
            (1, 131, 148),
            (4, 140, 157),
            (100, 255, 255),
            (-500, 0, 0),
            (0, 128, 128),
        ] {
            assert_eq!(sample(x, 0, 0).axes[2], linear);
            for m in 1..=2 {
                assert_eq!(sample(x, 0, m).axes[2], skip);
            }
        }
        assert_eq!(&sample(1, 1, 2).axes[2..], &[143, 143]);
        assert_eq!(&sample(1, 1, 1).axes[2..], &[148, 148]);
        assert_eq!(&sample(99, 99, 0).axes[2..], &[255, 255]);
    }
    #[test]
    fn sensitivity_from_first_count() {
        for mode in [1, 2] {
            let direct = |x, tick| mouse(x, 0, 100., 100., 20, mode | FIRST_COUNT, tick).axes();
            assert_eq!(direct(0, 4), [128, 128]);
            assert_eq!(direct(1, 4), [248, 128]);
            assert_eq!(direct(-1, 4), [8, 128]);
            assert_eq!(direct(1, 2), [255, 128]);
            assert_eq!(direct(1, 8), [198, 128]);
            assert_eq!(direct(2, 4), [255, 128]);
            assert_eq!(direct(-2, 4), [0, 128]);
        }
        let radial = mouse(3, 4, 2., -3., 20, 2 | FIRST_COUNT, 4);
        assert_eq!(radial.axes(), [146, 100]);
        let axis = mouse(3, 4, 2., -3., 20, 1 | FIRST_COUNT, 4);
        assert_eq!(axis.axes(), [154, 96]);
        for (mode, d) in [(0, 20), (1, 0), (2, 0)] {
            let linear = mouse(1, -1, 2., 3., d, mode | FIRST_COUNT, 4);
            assert_eq!(linear.axes(), [130, 125]);
        }
    }
    #[test]
    fn directions() {
        let make = |mask| gamepad(mask, Vector::default(), 0, 128, 128, 255);
        assert_eq!(make(5 << 15).hat, 8);
        assert_eq!(make(3 << 15).hat, 1);
        assert_eq!(make(3 << 19).axes, [219, 37, 128, 128]);
        assert_eq!(make(192).triggers, [128, 255]);
    }
    #[test]
    fn packets() {
        assert_eq!(crc32(b"123456789"), 0xcbf43926);
        let mut buf = [0; 79];
        let s = gamepad(2, Vector::default(), 2, 128, 255, 255);
        for mode in 0..3 {
            let size = unsafe { report(s, mode, 3, 12000, buf.as_mut_ptr()) };
            assert_eq!(size, if mode == 2 { 79 } else { 11 });
            assert_eq!(buf[0], 0xa1);
            assert_eq!(
                buf[if mode == 2 { 10 } else { 6 }],
                if mode == 0 { 0x18 } else { 0x28 }
            );
        }
    }
}
