package ns2pro

import (
	"context"
	"encoding/binary"
	"testing"
	"time"

	"github.com/Alia5/VIIPER/device"
)

func TestSourceTimingAndLoss(t *testing.T) {
	d, err := New(&device.CreateOptions{DeviceSpecific: `{"input_interval_ms":1,"source_paced":true}`})
	if err != nil {
		t.Fatal(err)
	}
	d.activeReportID = ReportIDCommon
	d.featureFlags |= FeatureIMU
	sample := *NewInputState()
	sample.GyroX = 120
	sample.Buttons = ButtonA
	sample.MotionTimestampUs = 10000
	d.UpdateInputState(sample)
	get := func() []byte {
		ctx, cancel := context.WithTimeout(context.Background(), 30*time.Millisecond)
		defer cancel()
		return d.nextPhysicalReport(ctx)
	}
	first := get()
	sample.MotionTimestampUs += 7500
	d.UpdateInputState(sample)
	second := get()
	if len(first) < 61 || len(second) < 61 || binary.LittleEndian.Uint32(second[43:])-binary.LittleEndian.Uint32(first[43:]) != 7500 {
		t.Fatal("source timestamps")
	}
	d.lastSourceArrival = time.Now().Add(-125 * time.Millisecond)
	gyroStop := get()
	if len(gyroStop) < 61 || binary.LittleEndian.Uint16(gyroStop[55:]) != 0 || gyroStop[5] == 0 {
		t.Fatal("gyro guard")
	}
	d.lastSourceArrival = time.Now().Add(-550 * time.Millisecond)
	released := get()
	if len(released) < 61 || released[5] != 0 || get() != nil {
		t.Fatal("release once and block")
	}
	sample.MotionTimestampUs += 620000
	d.UpdateInputState(sample)
	if v := get(); len(v) < 61 || v[5] == 0 {
		t.Fatal("did not resume")
	}
}
