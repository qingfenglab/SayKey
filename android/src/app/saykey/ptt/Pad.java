package app.saykey.ptt;

import android.content.Context;
import android.graphics.*;
import android.view.*;
import android.os.SystemClock;
import android.view.accessibility.AccessibilityNodeInfo;

// Draw at the actual available size, including small and split-screen windows.
final class Pad extends View {
    interface Touch {void hold(boolean pressed); void choose();}
    private final Paint brush=new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Touch action;
    private int activePointer=-1;
    private float radius,midX,midY;
    private boolean pushed;
    private Link.State state=Link.State.OFF;
    private Link link;
    Pad(Context context, Touch listener) {
        super(context); action=listener;
        setClickable(true); setFocusable(true);
        setContentDescription("选择电脑");
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_YES);
    }
    void update(Link current,Link.State next) {
        link=current;state=next;
        setContentDescription(state==Link.State.OFF?"选择电脑":state==Link.State.LIVE?"正在收音，松开结束":"按住说话");
        invalidate();
    }
    void release() {
        activePointer=-1;
        if(pushed) {pushed=false;action.hold(false);}
        invalidate();
    }
    @Override public boolean onTouchEvent(MotionEvent e) {
        int event=e.getActionMasked(),index=e.getActionIndex();
        if(event==MotionEvent.ACTION_DOWN) {
            if(Math.hypot(e.getX()-midX,e.getY()-midY)>radius*1.12)return false;
            activePointer=e.getPointerId(0);
            if(state==Link.State.READY) {
                pushed=true; getParent().requestDisallowInterceptTouchEvent(true);
                action.hold(true);invalidate();
            }
            return true;
        }
        if(event==MotionEvent.ACTION_CANCEL){release();return true;}
        if((event==MotionEvent.ACTION_UP || event==MotionEvent.ACTION_POINTER_UP)
            && e.getPointerId(index)==activePointer) {
            boolean choose=!pushed && state==Link.State.OFF;
            release(); if(choose) performClick();
        }
        return true;
    }
    @Override public boolean performClick(){super.performClick(); if(state==Link.State.OFF)action.choose();return true;}
    @Override public boolean onKeyDown(int code,KeyEvent event) {
        if(code==KeyEvent.KEYCODE_ENTER || code==KeyEvent.KEYCODE_DPAD_CENTER || code==KeyEvent.KEYCODE_SPACE){
            if(event.getRepeatCount()==0 && state==Link.State.READY){pushed=true;action.hold(true);}
            return true;
        }
        return super.onKeyDown(code,event);
    }
    @Override public boolean onKeyUp(int code,KeyEvent event){
        if(code==KeyEvent.KEYCODE_ENTER || code==KeyEvent.KEYCODE_DPAD_CENTER || code==KeyEvent.KEYCODE_SPACE){
            if(!pushed && state==Link.State.OFF)performClick();
            release();return true;
        }
        return super.onKeyUp(code,event);
    }
    @Override public void onInitializeAccessibilityNodeInfo(AccessibilityNodeInfo info) {
        super.onInitializeAccessibilityNodeInfo(info);
        info.setClassName("android.widget.Button");
    }
    private void fill(int color){brush.setShader(null);brush.setColor(color);brush.setStyle(Paint.Style.FILL);}
    private void stroke(int color,float width){fill(color);brush.setStyle(Paint.Style.STROKE);
        brush.setStrokeCap(Paint.Cap.ROUND);brush.setStrokeWidth(width);}
    @Override protected void onDraw(Canvas c) {
        midX=getWidth()/2f;midY=getHeight()/2f;
        radius=Math.min(Math.min(getWidth(),getHeight())*.365f,116*getResources().getDisplayMetrics().density);
        boolean live=state==Link.State.LIVE;
        boolean ready=state==Link.State.READY;
        boolean off=state==Link.State.OFF;
        float energy=live && link!=null ? link.level : 0f;
        float now=SystemClock.elapsedRealtime()%120000L/1000f;
        c.save();c.translate(midX,midY);c.scale(radius/100f,radius/100f);
        fill(live?0x2671E1C4:off?0x0E26404C:0x1525AE90);
        c.drawCircle(0,0,118+energy*14,brush);
        stroke(live?0x9941C7A5:off?0x30768D94:0x6089BCB0,1.1f);
        c.drawCircle(0,0,111+energy*6,brush);
        if(pushed)c.scale(.965f,.965f);
        fill(0xFF112D37);
        int top=off?0xFF32505B:live?0xFF0BAB8E:0xFF0D8374;
        int bottom=off?0xFF1C3540:live?0xFF006F60:0xFF00594D;
        brush.setShader(new LinearGradient(0,-100,0,100,top,bottom,Shader.TileMode.CLAMP));
        c.drawCircle(0,0,100,brush);
        if(live) {
            for(int i=-7;i<=7;i++) {
                float height=4f+(float)(energy*23f*(.55+.45*Math.sin(now*16+i*1.1))*(1-Math.abs(i)/10f));
                stroke(0xFFE3FFF7,4.7f);c.drawLine(i*7,-19-height,i*7,-19+height,brush);
            }
        } else {
            fill(off?0xFF9CE2D3:0xFFE2FFF7);
            c.drawRoundRect(-12,-48,12,-8,12,12,brush);
            stroke(0xFFFFFFFF,4);
            c.drawArc(-21,-41,21,1,0,180,false,brush);
            c.drawLine(0,2,0,12,brush); c.drawLine(-9,12,9,12,brush);
        }
        String text=off?"连接电脑":ready?"按住说话":live?"松开结束":
            state==Link.State.ARMING?"准备中":state==Link.State.DRAINING?"正在结束":
            state==Link.State.SHORTCUT?"发送中":"连接中";
        fill(0xFFFFFFFF);brush.setTextSize(17.5f);brush.setTypeface(Typeface.DEFAULT_BOLD);
        brush.setTextAlign(Paint.Align.CENTER);c.drawText(text,0,45,brush);c.restore();
        if(live)postInvalidateDelayed(42);
    }
}
