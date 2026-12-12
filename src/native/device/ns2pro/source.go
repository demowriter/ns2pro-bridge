// NS2 Pro assistant: deliver each fresh sample as soon as the host asks.
// On a radio stall send only the two safety transitions, not periodic repeats.
package ns2pro

import (
	"context"
	"time"
)

func (d *NS2Pro) nextPhysicalReport(ctx context.Context) []byte {
	for ctx.Err() == nil {
		if !d.reportsEnabled() {
			select {
			case <-ctx.Done():
				return nil
			case <-d.inputCh:
				continue
			}
		}
		d.stateMu.Lock()
		age := time.Since(d.lastSourceArrival)
		safe, stage := resampleSafetyState(*d.inputState, age)
		if stage > d.staleStage {
			d.staleStage = stage
			d.inputQueue.DiscardStale()
			safe.MotionTimestampUs += uint32(age.Microseconds())
			d.stateMu.Unlock()
			d.inputQueue.RecordRepeat()
			return d.inputReportForState(0, &safe)
		}
		if st, ok := d.inputQueue.Pop(); ok {
			d.stateMu.Unlock()
			return d.inputReportForState(0, &st)
		}
		d.stateMu.Unlock()
		// The interrupt endpoint holds its request until a real sample arrives.
		// Arm a deadline only while a gyro stop or button release is outstanding.
		var deadline <-chan time.Time
		var alarm *time.Timer
		if stage < 2 {
			timeout := 100 * time.Millisecond
			if stage == 1 {
				timeout = 500 * time.Millisecond
			}
			alarm = time.NewTimer(timeout - age)
			deadline = alarm.C
		}
		select {
		case <-ctx.Done():
		case <-d.inputCh:
		case <-deadline:
		}
		if alarm != nil {
			alarm.Stop()
		}
	}
	return nil
}
