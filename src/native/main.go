// NS2 Pro local host. The only exported device is the one controller.
// Fixed-size pipe messages come from our parent, never from a remote API.
package main

import (
	"context"
	"encoding/binary"
	"errors"
	"fmt"
	"io"
	"log/slog"
	"os"
	"os/exec"
	"path/filepath"
	"syscall"
	"time"

	"github.com/Alia5/VIIPER/device"
	"github.com/Alia5/VIIPER/device/ns2pro"
	server "github.com/Alia5/VIIPER/internal/server/usb"
	"github.com/Alia5/VIIPER/virtualbus"
)

func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
func run() error {
	cli := filepath.Join(os.Getenv("ProgramFiles"), "USBip", "usbip.exe")
	if _, err := os.Stat(cli); err != nil {
		return err
	}
	log := slog.New(slog.NewTextHandler(os.Stderr, &slog.HandlerOptions{Level: slog.LevelWarn}))
	slog.SetDefault(log)
	bus, err := virtualbus.NewWithBusID(1)
	if err != nil {
		return err
	}
	defer bus.Close()
	mode := "ns2pro"
	if len(os.Args) > 1 {
		mode = os.Args[1]
	}
	events := make(chan []byte, 64)
	d, err := makeOutput(mode, events)
	if err != nil {
		return err
	}
	defer d.close()
	devctx, err := bus.Add(d.dev)
	if err != nil {
		return err
	}
	meta := device.GetDeviceMeta(devctx)
	s := server.New(server.ServerConfig{Addr: "127.0.0.1:0", ConnectionTimeout: 30 * time.Second, BusCleanupTimeout: 5 * time.Second}, log, nil)
	if err := s.AddBus(bus); err != nil {
		return err
	}
	done := make(chan error, 4)
	go func() { done <- s.ListenAndServe() }()
	select {
	case <-s.Ready():
	case err := <-done:
		return err
	}
	defer s.Close()
	ctx, cancel := context.WithTimeout(context.Background(), 12*time.Second)
	defer cancel()
	// --once prevents Windows from persisting an attachment to a short-lived port.
	cmd := exec.CommandContext(ctx, cli, "--tcp-port", fmt.Sprint(s.GetListenPort()), "attach", "--remote", "127.0.0.1", "--bus-id", fmt.Sprintf("%d-%d", meta.BusID, meta.DevID), "--once", "--receive-mode", "low-latency", "--terse")
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true}
	go func() {
		// 28 bytes of controller state + 2 bytes of actual battery voltage.
		var b [30]byte
		var last uint16
		for {
			if _, e := io.ReadFull(os.Stdin, b[:]); e != nil {
				if errors.Is(e, io.EOF) {
					e = nil
				}
				done <- e
				return
			}
			st := ns2pro.NewInputState()
			if e := st.UnmarshalBinary(b[:28]); e != nil {
				done <- e
				return
			}
			volts := binary.LittleEndian.Uint16(b[28:])
			if d.volts != nil && volts >= 2800 && volts <= 4500 && (last == 0 || abs(int(volts)-int(last)) > 40) {
				last = volts
				d.volts(volts)
			}
			d.push(*st)
		}
	}()
	out, err := cmd.CombinedOutput()
	if err != nil {
		return fmt.Errorf("USB/IP attach %v %s", err, out)
	}
	fmt.Fprintf(os.Stderr, "USB/IP 127.0.0.1:%d -> %s\n", s.GetListenPort(), out)
	var ready [34]byte
	ready[32] = 128
	if _, err = os.Stdout.Write(ready[:]); err != nil {
		return err
	}
	for {
		select {
		case <-devctx.Done():
			return errors.New("USB/IP device detached")
		case err := <-done:
			return err
		case msg := <-events:
			if _, err := os.Stdout.Write(msg); err != nil {
				return err
			}
		}
	}
}
func abs(i int) int {
	if i < 0 {
		return -i
	}
	return i
}
