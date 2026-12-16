package app.saykey.ptt;

import android.Manifest;
import android.app.*;
import android.bluetooth.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.*;
import android.provider.Settings;
import android.text.*;
import android.view.*;
import android.widget.*;
import java.util.*;
import static android.view.ViewGroup.LayoutParams.*;

public final class Home extends Activity implements Link.Events {
    private static final int PAPER=0xFFF4F7F9,INK=0xFF132E38,MUTED=0xFF576B74,TEAL=0xFF05705F;
    private static final int REQUEST=73;
    private final Handler ui=new Handler(Looper.getMainLooper());
    private BluetoothAdapter bluetooth;
    private TextView title,status,action,timer,hint;
    private Button paste,enter;
    private Pad pad;
    private Link current;
    private BluetoothDevice selected;
    private AlertDialog pinDialog;
    private SharedPreferences prefs;
    private boolean foreground,chooseAfterSettings;
    private boolean warned;
    private static final int AMBER=0xFFAA4600;
    private void warnOnce(){
        if(warned)return;
        warned=true;
        try {
            Vibrator vibrator=getSystemService(Vibrator.class);
            if(vibrator!=null && vibrator.hasVibrator())
                vibrator.vibrate(VibrationEffect.createOneShot(85,VibrationEffect.DEFAULT_AMPLITUDE));
        }catch(RuntimeException ignored){} // Countdown works even if the phone disallows vibration.
    }
    private int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
    private LinearLayout row(boolean vertical) {
        LinearLayout parent=new LinearLayout(this);parent.setGravity(Gravity.CENTER_VERTICAL);
        parent.setOrientation(vertical?LinearLayout.VERTICAL:LinearLayout.HORIZONTAL);return parent;
    }
    private LinearLayout.LayoutParams box(int w,int h){return new LinearLayout.LayoutParams(w,h);}
    private TextView text(String s,int size,int color,boolean bold) {
        TextView t=new TextView(this);t.setText(s);t.setTextSize(size);t.setTextColor(color);
        if(bold)t.setTypeface(Typeface.DEFAULT_BOLD);
        t.setGravity(Gravity.CENTER_VERTICAL);t.setIncludeFontPadding(false);
        return t;
    }
    private GradientDrawable rounded(int color,int r) {
        GradientDrawable shape=new GradientDrawable(); shape.setColor(color);shape.setCornerRadius(dp(r));return shape;
    }
    private Button shortcut(Link.Shortcut key,int bg,int fg) {
        Button button=new Button(this);
        button.setText(key.label);button.setTextSize(21);button.setTextColor(fg);
        button.setTypeface(Typeface.DEFAULT_BOLD);button.setGravity(Gravity.CENTER);
        button.setStateListAnimator(null);button.setPadding(0,0,0,0);
        GradientDrawable face=rounded(bg,20);
        face.setStroke(dp(1),0x2005705F);
        button.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x3305705F),face,null));
        button.setOnClickListener(v->{
            if(current==null || !foreground || !hasWindowFocus())return;
            if(current.tap(key)){
                v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
                paste.setEnabled(false);enter.setEnabled(false);
                hint.setText("正在处理"+key.label+"…");
            }
        });
        return button;
    }
    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        bluetooth=getSystemService(BluetoothManager.class).getAdapter();
        prefs=getSharedPreferences("receiver",MODE_PRIVATE);
        FrameLayout frame=new FrameLayout(this);frame.setBackgroundColor(PAPER);
        if(Build.VERSION.SDK_INT>=30) {
            getWindow().setDecorFitsSystemWindows(false);
            frame.setOnApplyWindowInsetsListener((v,insets)->{
                Insets pad=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout());
                v.setPadding(pad.left,pad.top,pad.right,pad.bottom);return insets;
            });
        }
        LinearLayout root=row(true);
        root.setPadding(dp(22),dp(10),dp(22),dp(18));
        FrameLayout.LayoutParams content=new FrameLayout.LayoutParams(MATCH_PARENT,MATCH_PARENT,Gravity.CENTER);
        frame.addView(root,content);
        frame.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->{
            int width=Math.min(dp(536),r-l-frame.getPaddingLeft()-frame.getPaddingRight());
            if(width>0 && content.width!=width){content.width=width;root.setLayoutParams(content);}
            int usable=b-t-frame.getPaddingTop()-frame.getPaddingBottom();
            boolean compact=usable<dp(575);
            root.setPadding(dp(20),compact?0:dp(12),dp(20),compact?0:dp(18));
            if(root.getChildCount()>4) {
                root.getChildAt(0).setVisibility(compact?View.GONE:View.VISIBLE);
                root.getChildAt(root.getChildCount()-1).setVisibility(compact?View.GONE:View.VISIBLE);
                timer.setVisibility(usable<dp(390)?View.GONE:View.VISIBLE);
                View buttons=root.getChildAt(root.getChildCount()-2);
                int height=dp(compact?56:78);
                if(buttons.getLayoutParams().height!=height) {
                    buttons.getLayoutParams().height=height;buttons.requestLayout();
                }
            }
        });
        LinearLayout header=row(false);
        ImageView brand=new ImageView(this);brand.setImageResource(R.drawable.mark);
        header.addView(brand,box(dp(39),dp(39)));
        TextView brandText=text("语键",23,INK,true);brandText.setPadding(dp(10),0,0,0);
        header.addView(brandText,new LinearLayout.LayoutParams(0,MATCH_PARENT,1f));
        TextView help=text("连接帮助",14,TEAL,true);help.setGravity(Gravity.CENTER);
        help.setOnClickListener(v->help());header.addView(help,box(dp(77),dp(48)));
        root.addView(header,box(MATCH_PARENT,dp(62)));
        LinearLayout panel=row(false);panel.setPadding(dp(19),dp(12),dp(13),dp(12));
        GradientDrawable bg=rounded(Color.WHITE,22);bg.setStroke(dp(1),0xFFE4EAED);panel.setBackground(bg);
        LinearLayout device=row(true);title=text("还未连接电脑",17,INK,true);
        title.setSingleLine(true);title.setEllipsize(TextUtils.TruncateAt.END);
        status=text("蓝牙连接",12,MUTED,false);status.setPadding(0,dp(6),0,0);
        device.addView(title,box(MATCH_PARENT,WRAP_CONTENT));device.addView(status,box(MATCH_PARENT,WRAP_CONTENT));
        panel.addView(device,new LinearLayout.LayoutParams(0,WRAP_CONTENT,1f));
        action=text("选择电脑",14,TEAL,true);action.setGravity(Gravity.CENTER);action.setBackground(rounded(0xFFE6F5EF,14));
        action.setOnClickListener(v->choose());panel.addView(action,box(dp(90),dp(46)));
        LinearLayout.LayoutParams card=box(MATCH_PARENT,dp(86));card.topMargin=dp(14);root.addView(panel,card);
        timer=text("00:00",26,INK,true);timer.setTypeface(Typeface.MONOSPACE,Typeface.BOLD);
        timer.setGravity(Gravity.BOTTOM|Gravity.CENTER_HORIZONTAL);
        root.addView(timer,new LinearLayout.LayoutParams(MATCH_PARENT,dp(40),.22f));
        pad=new Pad(this,new Pad.Touch(){
            public void hold(boolean down){
                if(current==null)return;
                if(down && !allowed()){choose();return;}
                current.press(down);
                if(down)pad.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
            }
            public void choose(){Home.this.choose();}
        });
        root.addView(pad,new LinearLayout.LayoutParams(MATCH_PARENT,0,1.0f));
        hint=text("",15,MUTED,false);hint.setGravity(Gravity.TOP|Gravity.CENTER_HORIZONTAL);
        hint.setMaxLines(2);root.addView(hint,new LinearLayout.LayoutParams(MATCH_PARENT,dp(43),.16f));
        LinearLayout shortcuts=row(false);shortcuts.setMotionEventSplittingEnabled(false);
        paste=shortcut(Link.Shortcut.PASTE,0xFFD8F2E9,TEAL);
        enter=shortcut(Link.Shortcut.ENTER,Color.WHITE,INK);
        shortcuts.addView(paste,new LinearLayout.LayoutParams(0,MATCH_PARENT,1f));
        LinearLayout.LayoutParams right=new LinearLayout.LayoutParams(0,MATCH_PARENT,1f);
        right.leftMargin=dp(16);
        shortcuts.addView(enter,right);
        root.addView(shortcuts,box(MATCH_PARENT,dp(78)));
        TextView privacy=text("仅按住时收音   ·   蓝牙直连   ·   不保存录音",12,MUTED,false);
        privacy.setGravity(Gravity.CENTER);root.addView(privacy,box(MATCH_PARENT,dp(36)));
        setContentView(frame);
        render(Link.State.OFF,"先在电脑打开「语键」接收端");
    }
    private boolean permitted(String key){return checkSelfPermission(key)==PackageManager.PERMISSION_GRANTED;}
    private boolean allowed(){return permitted(Manifest.permission.RECORD_AUDIO) &&
            (Build.VERSION.SDK_INT<31 || permitted(Manifest.permission.BLUETOOTH_CONNECT));}
    private void choose() {
        if(current!=null) {
            String[] items={"断开连接","切换电脑","系统蓝牙设置"};
            new AlertDialog.Builder(this).setTitle("管理连接").setItems(items,(d,i)->{
                closeLink();if(i==1)choose();else if(i==2)settings();
            }).show();return;
        }
        if(bluetooth==null){hint.setText("这台设备不支持经典蓝牙");return;}
        if(!allowed()) {
            String[] need=Build.VERSION.SDK_INT>=31?
                    new String[]{Manifest.permission.BLUETOOTH_CONNECT,Manifest.permission.RECORD_AUDIO}:
                    new String[]{Manifest.permission.RECORD_AUDIO};
            requestPermissions(need,REQUEST);return;
        }
        try {
            if(!bluetooth.isEnabled()) {settings();return;}
            List<BluetoothDevice> peers=new ArrayList<>();
            for(BluetoothDevice d:bluetooth.getBondedDevices())
                if(d.getType()!=BluetoothDevice.DEVICE_TYPE_LE)peers.add(d);
            Collections.sort(peers,(a,b)->Integer.compare(rank(a),rank(b)));
            String[] names=new String[peers.size()];
            for(int i=0;i<peers.size();i++)names[i]=name(peers.get(i));
            AlertDialog.Builder builder=new AlertDialog.Builder(this).setTitle("选择已配对的电脑")
                    .setNegativeButton("取消",null).setPositiveButton("去蓝牙配对",(d,w)->settings());
            if(names.length>0)builder.setItems(names,(d,i)->connect(peers.get(i)));
            else builder.setMessage("手机和电脑还没配对。请打开电脑蓝牙设置，在手机系统蓝牙里和电脑完成配对。");
            builder.show();
        } catch(SecurityException ex){hint.setText("请在应用权限中允许附近设备");}
    }
    private int rank(BluetoothDevice device) {
        if(device.getAddress().equals(prefs.getString("last","")))return 0;
        BluetoothClass c=device.getBluetoothClass();
        return c!=null && c.getMajorDeviceClass()==BluetoothClass.Device.Major.COMPUTER?1:2;
    }
    private String name(BluetoothDevice d){
        if(d==null)return "还未连接电脑";
        try{String n=d.getName();return n==null || n.isEmpty()?"已配对的设备":n;}
        catch(SecurityException ignored){return "蓝牙设备";}
    }
    private void settings(){chooseAfterSettings=true;startActivity(new Intent(Settings.ACTION_BLUETOOTH_SETTINGS));}
    @Override public void onRequestPermissionsResult(int request,String[] permissions,int[] results){
        super.onRequestPermissionsResult(request,permissions,results);
        if(request!=REQUEST)return;
        if(allowed())choose();
        else new AlertDialog.Builder(this).setTitle("需要两项权限")
            .setMessage("附近设备用于连接电脑，麦克风仅在按住说话时使用。可以在应用设置中开启。")
            .setNegativeButton("稍后",null).setPositiveButton("应用设置",(d,i)->startActivity(
                new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,android.net.Uri.parse("package:"+getPackageName())))).show();
    }
    private void help(){
        new AlertDialog.Builder(this).setTitle("连接电脑")
            .setMessage("1. 在电脑打开「语键」接收端，在系统蓝牙设置中和手机配对。\n\n2. 点「选择电脑」，选中电脑名，首次输入电脑显示的 6 位连接码。\n\n3. 在电脑点一下输入框。手机按住圆键，出现波形后说话，松手结束。单次最多 5 分钟，剩 30 秒时短振并倒计时。电脑输入设备选 CABLE Output。\n\n4. 在电脑勾选「允许粘贴和回车」。粘贴使用电脑剪贴板，回车在当前窗口执行 Enter，可能直接发送消息。两个键独立使用。")
            .setPositiveButton("知道了",null).show();
    }
    private void connect(BluetoothDevice d){
        closeLink();selected=d; current=new Link(d,this);
        render(Link.State.CONNECTING,"正在连接电脑接收端…"); current.start();
    }
    private void closeLink(){
        pad.release();
        Link old=current;current=null;
        if(old!=null)old.shutdownLink();
        if(pinDialog!=null){pinDialog.dismiss();pinDialog=null;}
        selected=null;render(Link.State.OFF,"先在电脑打开「语键」接收端");
    }
    private void enterCode(Link link){
        LinearLayout body=row(true);body.setPadding(dp(25),dp(8),dp(25),0);
        EditText code=new EditText(this);code.setInputType(InputType.TYPE_CLASS_NUMBER);
        code.setFilters(new InputFilter[]{new InputFilter.LengthFilter(6)});
        code.setTextSize(26);code.setGravity(Gravity.CENTER);code.setLetterSpacing(.17f);code.setHint("000000");
        body.addView(code,box(MATCH_PARENT,dp(70)));
        pinDialog=new AlertDialog.Builder(this).setTitle("输入电脑上的 6 位连接码").setView(body)
            .setNegativeButton("取消",(d,w)->closeLink()).setPositiveButton("确认连接",null)
            .setOnCancelListener(d->closeLink()).create();
        pinDialog.setOnShowListener(d->pinDialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v->{
            String s=code.getText().toString();
            if(!s.matches("[0-9]{6}")){code.setError("请输入 6 位数字");return;}
            pinDialog.dismiss();pinDialog=null;link.submit(s);
        }));
        pinDialog.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE);
        pinDialog.show();code.requestFocus();
    }
    @Override public void state(Link link,Link.State state,String message){
        ui.post(()->{
            if(link!=current)return;
            if(state==Link.State.OFF) {closeLink();hint.setText(message);return;}
            if(state==Link.State.PIN)enterCode(link);
            if(state==Link.State.READY && selected!=null) {
                prefs.edit().putString("last",selected.getAddress()).apply();
            }
            render(state,message);
        });
    }
    private void render(Link.State state,String note){
        boolean off=state==Link.State.OFF, live=state==Link.State.LIVE;
        boolean ready=state==Link.State.READY || state==Link.State.DRAINING || state==Link.State.ARMING || state==Link.State.SHORTCUT;
        boolean enabled=state==Link.State.READY;
        boolean canPaste=enabled || state==Link.State.DRAINING;
        paste.setEnabled(canPaste);enter.setEnabled(enabled);
        paste.setAlpha(canPaste?1f:.42f);enter.setAlpha(enabled?1f:.42f);
        title.setText(name(selected));
        status.setText(live?"●  正在收音":ready?"●  蓝牙已连接":off?"蓝牙未连接":"正在连接…");
        status.setTextColor(ready||live?TEAL:MUTED);
        action.setText(off?"选择电脑":"管理连接");action.setEnabled(!live && state!=Link.State.ARMING);
        hint.setTextColor(MUTED);hint.setText(note);pad.update(current,state);
        if(live)warned=false;
        timer.setTextColor(live?TEAL:off?0xFF82929B:INK);
        timer.setText(off?"– – : – –":"00:00");
        if(live)getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    }
    private final Runnable tick=new Runnable() {
        public void run(){
            if(!foreground)return;
            Link link=current;
            if(link!=null) {
                link.checkDeadline();
                if(link.phase==Link.State.LIVE) {
                    long elapsed=SystemClock.elapsedRealtime()-link.liveStart;
                    long left=Math.max(0,Link.LIMIT_MS-elapsed);
                    boolean warning=left<=Link.WARNING_MS;
                    long secs=warning?(left+999)/1000:elapsed/1000;
                    if(warning){
                        if(left>0)warnOnce();
                        timer.setTextColor(AMBER);
                        hint.setTextColor(AMBER);
                        hint.setText(left>0?"剩余 "+secs+" 秒，满 5 分钟自动结束":"已满 5 分钟，正在结束收音");
                    }
                    timer.setText(String.format(Locale.ROOT,"%02d:%02d",secs/60,secs%60));
                }
            }
            ui.postDelayed(this,250);
        }
    };
    @Override protected void onResume(){
        super.onResume();foreground=true;ui.removeCallbacks(tick);ui.post(tick);
        if(chooseAfterSettings){chooseAfterSettings=false;if(allowed()&&bluetooth!=null&&bluetooth.isEnabled())choose();return;}
        String last=prefs.getString("last","");
        if(current!=null || last.isEmpty() || !allowed() || bluetooth==null)return;
        try {
            if(bluetooth.isEnabled())for(BluetoothDevice d:bluetooth.getBondedDevices())
                if(d.getAddress().equals(last)){connect(d);break;}
        } catch(SecurityException ignored){}
    }
    private void stopTouch(){
        if(pad!=null)pad.release();
        if(current!=null)current.cancelPending();
    }
    @Override protected void onPause(){stopTouch();super.onPause();}
    @Override public void onWindowFocusChanged(boolean focus){super.onWindowFocusChanged(focus);if(!focus)stopTouch();}
    @Override protected void onStop(){foreground=false;ui.removeCallbacks(tick);closeLink();super.onStop();}
}
