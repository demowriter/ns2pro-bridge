package main

import (
	"github.com/Alia5/VIIPER/device/ns2pro"
	"github.com/Alia5/VIIPER/device/xbox360"
	"testing"
)

func TestXboxLayout(t *testing.T) {
	s := ns2pro.NewInputState()
	if asXbox(*s) != (xbox360.InputState{}) {
		t.Fatal("neutral")
	}
	for _, pair := range [][2]uint32{
		{ns2pro.ButtonB, 0x1000}, {ns2pro.ButtonA, 0x2000}, {ns2pro.ButtonY, 0x4000}, {ns2pro.ButtonX, 0x8000},
		{ns2pro.ButtonUp, 1}, {ns2pro.ButtonDown, 2}, {ns2pro.ButtonLeft, 4}, {ns2pro.ButtonRight, 8},
		{ns2pro.ButtonPlus, 16}, {ns2pro.ButtonMinus, 32}, {ns2pro.ButtonLeftStick, 64}, {ns2pro.ButtonRightStick, 128},
		{ns2pro.ButtonL, 256}, {ns2pro.ButtonR, 512}, {ns2pro.ButtonHome, 1024},
		{ns2pro.ButtonCapture | ns2pro.ButtonC, 0},
	} {
		s.Buttons = pair[0]
		if asXbox(*s).Buttons != pair[1] {
			t.Errorf("incorrect mapping %v", pair)
		}
	}
	s.Buttons = ns2pro.ButtonZL | ns2pro.ButtonZR
	s.LX, s.LY, s.RX, s.RY = 0, 4095, 4095, 0
	if asXbox(*s) != (xbox360.InputState{LT: 255, RT: 255, LX: -32768, LY: 32767, RX: 32767, RY: -32768}) {
		t.Fatal("limits")
	}
	for i := uint16(1); i < 4096; i++ {
		s.LX, s.RX = i-1, i
		v := asXbox(*s)
		if v.LX >= v.RX {
			t.Fatal("non-increasing axis")
		}
	}
}
func TestOutputIdentities(t *testing.T) {
	for mode, want := range map[string][2]uint16{"ns2pro": {0x57e, 0x2069}, "nspro": {0x57e, 0x2009}, "xbox360": {0x45e, 0x28e}} {
		o, err := makeOutput(mode, make(chan []byte, 1))
		if err != nil {
			t.Fatal(err)
		}
		d := o.dev.GetDescriptor().Device
		if d.IDVendor != want[0] || d.IDProduct != want[1] {
			t.Fatal(mode)
		}
		o.close()
	}
	if _, err := makeOutput("unknown", nil); err == nil {
		t.Fatal("unknown mode accepted")
	}
}
