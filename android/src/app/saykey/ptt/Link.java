package app.saykey.ptt;

import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothSocket;
import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.os.SystemClock;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.UUID;

// A single worker owns all frame writes. UI release/disconnect never needs the stream lock.
final class Link extends Thread {
    static final UUID SERVICE = UUID.fromString("0dc7ecd0-f27a-4c27-9dd5-71c88eb76ef3");
    static final int RATE=16000, FRAME=640;
    static final int LIMIT_MS=300000, WARNING_MS=30000;
    static final int MAX_FRAMES=LIMIT_MS/20, TAP_TTL_MS=1200;
    enum State { CONNECTING, PIN, READY, SHORTCUT, ARMING, LIVE, DRAINING, OFF }
    enum Shortcut {
        PASTE('V',"粘贴"), ENTER('J',"回车");
        final char op;
        final String label;
        Shortcut(char op,String label){this.op=op;this.label=label;}
    }
    interface Events { void state(Link link, State state, String hint); }
    interface Transport extends java.io.Closeable {
        void open() throws IOException;
        InputStream input() throws IOException;
        OutputStream output() throws IOException;
    }
    static final class Rfcomm implements Transport {
        final BluetoothSocket socket;
        Rfcomm(BluetoothDevice device) throws IOException {
            socket=device.createRfcommSocketToServiceRecord(SERVICE);
        }
        public void open() throws IOException {socket.connect();}
        public InputStream input() throws IOException {return socket.getInputStream();}
        public OutputStream output() throws IOException {return socket.getOutputStream();}
        public void close() throws IOException {socket.close();}
    }
    private final Events events;
    private final BluetoothDevice device;
    private final Object wake=new Object();
    private volatile boolean stopped, held;
    private volatile Transport socket;
    private InputStream in;
    private OutputStream out;
    private String pin;
    private Shortcut pending,previous;
    private boolean finishing;
    private long requestedAt;
    volatile State phase=State.CONNECTING;
    volatile long lastProgress=SystemClock.elapsedRealtime(), liveStart;
    volatile float level;
    volatile String timedOut;
    Link(BluetoothDevice d, Events e) {super("SayKey link"); device=d; events=e;}
    private void state(State next,String hint) {
        phase=next; progress(); events.state(this,next,hint);
    }
    private void progress(){lastProgress=SystemClock.elapsedRealtime();}
    void submit(String code){synchronized(wake){pin=code; wake.notifyAll();}}
    void press(boolean value) {
        synchronized(wake) {
            if(value && (phase!=State.READY || pending!=null || stopped)) return;
            if(!value && held && phase==State.LIVE && !stopped){
                finishing=true;
                state(State.DRAINING,"正在结束收音，现在可以点粘贴");
            }
            held=value; wake.notifyAll();
        }
    }
    boolean tap(Shortcut key) {
        synchronized(wake) {
            long now=SystemClock.elapsedRealtime();
            boolean draining=key==Shortcut.PASTE && phase==State.DRAINING;
            if(stopped || held || (phase!=State.READY && !draining) || pending!=null ||
                    (key==previous && now-requestedAt<400))return false;
            pending=previous=key;
            requestedAt=now;
            state(State.SHORTCUT,draining?"已收到，收音结束后粘贴":"正在发送"+key.label+"键…");
            wake.notifyAll();
            return true;
        }
    }
    void cancelPending() {
        synchronized(wake) {
            if(pending!=null){
                pending=null;previous=null;
                state(finishing?State.DRAINING:State.READY,"已取消待发送的按键");
            }
        }
    }
    private String sendShortcut(Shortcut key) throws IOException {
        // Do not replay a tap after a delayed heartbeat or a missing acknowledgement.
        if(stopped || SystemClock.elapsedRealtime()-requestedAt>TAP_TTL_MS)return "等待超时，按键未发送";
        write(key.op);
        switch(reply()) {
            case 'K': return key==Shortcut.PASTE?"已发送 Ctrl + V":"已发送回车键";
            case 'L': return "请在电脑接收端勾选「允许粘贴和回车」";
            case 'W': return "请先在电脑上点一下目标输入框";
            case 'C': return "电脑剪贴板暂不可用，未发送粘贴";
            case 'M': return "电脑焦点已切换，已取消粘贴";
            case 'U': return "请松开电脑按键，稍后再试";
            case 'F': return "按键发送失败，请检查电脑窗口";
            default: throw new IOException("shortcut");
        }
    }
    void shutdownLink() {
        stopped=true; press(false);
        Transport closing=socket;
        if(closing!=null) try{closing.close();}catch(IOException ignored){}
        interrupt();
    }
    void checkDeadline() {
        if(stopped || phase==State.OFF) return;
        long timeout=phase==State.CONNECTING?20000:phase==State.PIN?58000:phase==State.READY?10500:
                phase==State.SHORTCUT?2600:4600;
        if(SystemClock.elapsedRealtime()-lastProgress>timeout) {
            timedOut=phase==State.SHORTCUT?"未收到确认，请先检查电脑上的结果":
                    phase==State.PIN?"连接码已超时，请重新连接":"蓝牙超时，请靠近电脑后重连";
            shutdownLink();
        }
    }
    private int reply() throws IOException {
        int result=in.read();
        if(result<0) throw new IOException("disconnect");
        progress(); return result;
    }
    private void write(int op) throws IOException {out.write(op);out.flush();}
    private void require(int expected) throws IOException {
        if(reply()!=expected)throw new IOException("unexpected response");
    }
    public void run() {
        String reason="连接失败，请打开电脑接收端";
        try {
            socket=new Rfcomm(device);
            if(stopped) return;
            socket.open(); progress();
            in=socket.input();out=socket.output();
            out.write("QYM1".getBytes(StandardCharsets.US_ASCII));out.flush();
            int auth=reply();
            if(auth=='N') {
                state(State.PIN,"在电脑接收端查看 6 位连接码");
                synchronized(wake){while(pin==null && !stopped)wake.wait();}
                if(stopped)return;
                reason="连接码不正确，请重新连接";
                out.write(pin.getBytes(StandardCharsets.US_ASCII));out.flush();auth=reply();
            }
            if(auth!='K')return;
            reason="蓝牙已断开，点击重新连接";
            state(State.READY,"按住圆键说话，松手结束");
            while(!stopped) {
                Shortcut key;
                boolean begin;
                synchronized(wake){
                    if(!held && pending==null && !stopped)wake.wait(3200);
                    if(stopped)break;
                    key=pending;pending=null;
                    begin=held;
                    if(begin)state(State.ARMING,"正在打开麦克风");
                }
                if(key!=null){
                    String note=sendShortcut(key);
                    if(!stopped)state(State.READY,note);
                    continue;
                }
                if(!begin) {write('P');require('P');continue;}
                String note=record();
                synchronized(wake){
                    finishing=false;
                    if(!stopped && pending==null)state(State.READY,note);
                }
            }
        } catch(InterruptedException ex) {Thread.currentThread().interrupt();}
        catch(SecurityException ex) {reason="请允许附近设备和麦克风权限";}
        catch(IllegalStateException | IllegalArgumentException ex) {reason="无法使用麦克风，请检查录音权限";}
        catch(IOException ex) {
            if("cable".equals(ex.getMessage())) reason="电脑音频不可用，请检查 CABLE Input";
            if(phase==State.SHORTCUT)reason="未收到按键确认，请检查电脑结果及接收端版本";
        } finally {
            level=0;
            Transport closing=socket;
            if(closing!=null)try{closing.close();}catch(IOException ignored){}
            state(State.OFF,timedOut!=null?timedOut:reason);
        }
    }
    private String record() throws IOException,InterruptedException {
        // Avoid firing a shortcut on a stray tap.
        Thread.sleep(100);
        if(!held || stopped)return "按住圆键，亮起后开始说话";
        int channel=AudioFormat.CHANNEL_IN_MONO, format=AudioFormat.ENCODING_PCM_16BIT;
        int size=AudioRecord.getMinBufferSize(RATE,channel,format);
        if(size<=0)throw new IllegalStateException();
        AudioRecord recorder=new AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION,
                RATE,channel,format,Math.max(size*2,FRAME*40));
        boolean started=false,limit=false;
        try {
            if(recorder.getState()!=AudioRecord.STATE_INITIALIZED)throw new IllegalStateException();
            if(!held || stopped)return "按住圆键，亮起后开始说话";
            recorder.startRecording(); started=true;
            if(recorder.getRecordingState()!=AudioRecord.RECORDSTATE_RECORDING)throw new IllegalStateException();
            write('B');int answer=reply();
            if(answer=='U'){
                held=false;
                return "请先松开电脑上的快捷键再试";
            }
            if(answer!='R')throw new IOException("cable");
            liveStart=SystemClock.elapsedRealtime();
            state(State.LIVE,"松开圆键结束收音");
            byte[] packet=new byte[FRAME+1]; packet[0]='A';
            int frames=0;
            while(held && !stopped) {
                int done=0;
                while(done<FRAME && held && !stopped) {
                    int n=recorder.read(packet,1+done,FRAME-done,AudioRecord.READ_BLOCKING);
                    if(n<=0)throw new IllegalStateException();
                    done+=n;
                }
                if(done!=FRAME)break;
                int peak=0;
                for(int i=1;i<packet.length;i+=2) {
                    int value=(packet[i]&255)|(packet[i+1]<<8);
                    peak=Math.max(peak,Math.abs(value));
                }
                level=Math.min(1f,(float)Math.sqrt(peak/14000f));
                out.write(packet); progress();
                if(++frames>=MAX_FRAMES || SystemClock.elapsedRealtime()-liveStart>=LIMIT_MS){
                    limit=true;held=false;break;
                }
            }
        } finally {
            level=0;
            try {if(started) recorder.stop();}finally{recorder.release();}
        }
        if(stopped)return "";
        synchronized(wake){
            finishing=true;
            if(phase!=State.DRAINING && pending==null)state(State.DRAINING,"正在结束收音，现在可以点粘贴");
        }
        write('E');require('D');
        return limit?"已满 5 分钟，松手后可继续":"已结束，再按住可继续";
    }
}
