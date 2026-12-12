// Local controller outputs. Exactly one endpoint per USB/IP host.
package main

import (
	"fmt"
	"github.com/Alia5/VIIPER/device"
	"github.com/Alia5/VIIPER/device/ns2pro"
	"github.com/Alia5/VIIPER/device/nspro"
	"github.com/Alia5/VIIPER/device/xbox360"
	"github.com/Alia5/VIIPER/usb"
)

type output struct {
	dev   usb.Device
	push  func(ns2pro.InputState)
	volts func(uint16)
	close func()
}

func makeOutput(mode string, events chan<- []byte) (*output, error) {
	feedback := func(data []byte) {
		var b [34]byte
		copy(b[:], data)
		b[32] |= 1
		select {
		case events <- b[:]:
		default:
		}
	}
	switch mode {
	case "ns2pro":
		d, err := ns2pro.New(&device.CreateOptions{DeviceSpecific: `{"serial_number":"NS2PRO-WIRELESS-B2","input_interval_ms":1,"source_paced":true}`})
		if err != nil {
			return nil, err
		}
		close := d.SetOutputCallback(func(f ns2pro.OutputState) {
			b, _ := f.MarshalBinary()
			if b[32]&1 != 0 {
				feedback(b)
			}
		})
		return &output{d, d.UpdateInputState, d.UpdateWirelessBattery, close}, nil
	case "nspro":
		d, err := nspro.New(&device.CreateOptions{DeviceSpecific: `{"serial_number":"NS2PRO-S1"}`})
		if err != nil {
			return nil, err
		}
		close := d.SetOutputCallback(func(f [nspro.FeedbackSize]byte) {
			if f[8]&1 != 0 {
				feedback(f[:])
			}
		})
		return &output{d, d.UpdateInputState, nil, close}, nil
	case "xbox360":
		d, err := xbox360.New(&device.CreateOptions{DeviceSpecific: `{"serial_number":"NS2PRO-X3","source_paced":true}`})
		if err != nil {
			return nil, err
		}
		d.SetRumbleCallback(func(f xbox360.XRumbleState) { feedback([]byte{f.LeftMotor, f.RightMotor}) })
		return &output{d, func(s ns2pro.InputState) { d.UpdateInputState(asXbox(s)) }, nil, func() { d.SetRumbleCallback(nil) }}, nil
	default:
		return nil, fmt.Errorf("unknown output %q", mode)
	}
}

// Map by position. Nintendo B/A/Y/X are the south/east/west/north buttons.
var xboxKeys = [][2]uint32{
	{ns2pro.ButtonB, xbox360.ButtonA}, {ns2pro.ButtonA, xbox360.ButtonB},
	{ns2pro.ButtonY, xbox360.ButtonX}, {ns2pro.ButtonX, xbox360.ButtonY},
	{ns2pro.ButtonL, xbox360.ButtonLShoulder}, {ns2pro.ButtonR, xbox360.ButtonRShoulder},
	{ns2pro.ButtonLeftStick, xbox360.ButtonLThumb}, {ns2pro.ButtonRightStick, xbox360.ButtonRThumb},
	{ns2pro.ButtonMinus, xbox360.ButtonBack}, {ns2pro.ButtonPlus, xbox360.ButtonStart},
	{ns2pro.ButtonHome, xbox360.ButtonGuide}, {ns2pro.ButtonUp, xbox360.ButtonDPadUp},
	{ns2pro.ButtonDown, xbox360.ButtonDPadDown}, {ns2pro.ButtonLeft, xbox360.ButtonDPadLeft},
	{ns2pro.ButtonRight, xbox360.ButtonDPadRight},
}

func asXbox(s ns2pro.InputState) xbox360.InputState {
	axis := func(a uint16) int16 {
		v := int(min(a, 4095)) - 2048
		if v <= 0 {
			return int16(v * 16)
		}
		return int16((v*32767 + 1023) / 2047)
	}
	x := xbox360.InputState{LX: axis(s.LX), LY: axis(s.LY), RX: axis(s.RX), RY: axis(s.RY)}
	if s.Buttons&ns2pro.ButtonZL != 0 {
		x.LT = 255
	}
	if s.Buttons&ns2pro.ButtonZR != 0 {
		x.RT = 255
	}
	for _, pair := range xboxKeys {
		if s.Buttons&pair[0] != 0 {
			x.Buttons |= pair[1]
		}
	}
	return x
}
