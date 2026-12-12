// NS2Pro: update only the power fields without reassigning the descriptor.
package ns2pro

func (d *NS2Pro) UpdateWirelessBattery(mv uint16) {
	d.stateMu.Lock()
	defer d.stateMu.Unlock()
	d.metaState.ExternalPower = false
	d.metaState.BatteryVolts = mv
	d.metaState.BatteryLevel = uint8(min(9, max(0, (int(mv)-3200)/100)))
}
