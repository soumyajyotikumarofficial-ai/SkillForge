"""Edit opt-in SF_FILM Playwright recordings. Requires Pillow and imageio-ffmpeg."""
import json, re, subprocess as sp, tempfile
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import imageio_ffmpeg

root=Path(__file__).resolve().parents[1]
film=root/'frontend/frontend-app/test-results/full'
ff=imageio_ffmpeg.get_ffmpeg_exe()
out=root/'LinkedIn'
out.mkdir(exist_ok=True)
navy='#091629'
aqua='#5ce5c5'
white='#f3f8ff'
def font(n): return ImageFont.truetype('segoeuib.ttf',n)
def run(*args):
    sp.run([ff,'-loglevel','error','-y','-threads','2',*map(str,args)],check=True)

def title(end=False):
    im=Image.new('RGB',(1600,900),navy)
    d=ImageDraw.Draw(im)
    d.text((105,85),'SkillForge',fill=aqua,font=font(58))
    d.text((1490,110),'PRODUCT DEMO   /   SYNTHETIC DATA',anchor='rt',fill='#a6b9d8',font=font(24))
    d.line((110,201,1490,201),fill='#324763',width=2)
    lines=('What would you change','about hiring?') if end else ('From application','to selection')
    for i,t in enumerate(lines): d.text((100,255+i*140),t,fill=aqua if i else white,font=font(116))
    d.text((110,690),'Built with .NET, PostgreSQL and Vite' if end else 'A candidate and recruiter walkthrough',fill=white,font=font(44))
    return im

tracks={}
for role in ['public','candidate','recruiter','alternate']:
    meta=json.loads((film/(role+'.json')).read_text())
    path=film/(role+'.webm')
    probe=sp.run([ff,'-i',str(path)],capture_output=True).stderr.decode(errors='ignore')
    h,m,s=re.search(r'Duration: (\d+):(\d+):([\d.]+)',probe).groups()
    length=3600*int(h)+60*int(m)+float(s)
    tracks[role]={key:max(0,length-(meta['end']-time)/1000) for key,time in meta['times'].items()}
    print(role,round(length,1),{k:round(v,1) for k,v in tracks[role].items()},flush=True)

# Each range follows a browser action and its confirmed result.
clips=[
 ('public','01','01','OPEN ROLE','Explore the Backend Engineer vacancy',3,0),
 ('candidate','assessment','assessment','CANDIDATE','Check resume feedback before applying',4,0),
 ('candidate','browse','02','CANDIDATE','Check the match and choose a resume',5,1),
 ('candidate','02','03','CANDIDATE','Apply and share the selected resume',4,0),
 ('recruiter','04','review','RECRUITER','Move the application into review',4,0),
 ('recruiter','review','shortlist','RECRUITER','Shortlist the candidate',4,0),
 ('candidate','05','05','CANDIDATE','See the decision in Applications',3,0),
 ('recruiter','interview','selected','RECRUITER','Record the interview and selection decision',5,0),
 ('candidate','history','history','CANDIDATE','Follow the full application history',4,0),
 ('alternate','started','withdrawn','SECOND CANDIDATE','Withdraw a different application',4,0),
 ('recruiter','paused','published','RECRUITER','Pause a listing and reopen it',4,0),
 ('recruiter','brief','06','PROJECT PLANNING','Describe the work and delivery date',5,1),
 ('recruiter','plan','07','PROJECT PLANNING','Edit the estimated team and save a revision',5,1),
 ('recruiter','07','08','PROJECT PLANNING','Approve the plan to create private drafts',5,1),
 ('recruiter','09','09','VACANCIES','Review the requirements before publishing',4,1)]
with tempfile.TemporaryDirectory() as directory:
    tmp=Path(directory)
    encode=['-c:v','libx264','-preset','ultrafast','-crf','16','-pix_fmt','yuv420p','-threads','2','-an']
    parts=[]
    def slate(end):
        image=title(end)
        if not end: image.save(out/'SkillForge-cover.png')
        image.save(tmp/'title.png')
        parts.append(tmp/('end.mp4' if end else 'intro.mp4'))
        run('-loop','1','-framerate',25,'-i',tmp/'title.png','-t',3,*encode,parts[-1])
    slate(False)
    for i,(role,a,b,label,caption,seconds,wide) in enumerate(clips,1):
        t=tracks[role]
        start=max(0,t[a]-0.35)
        duration=max(1.5,t[b]+1.25-start)
        if a==b: start=max(0,t[b]-.1); duration=1.35
        bar=Image.new('RGB',(1600,100),navy)
        d=ImageDraw.Draw(bar)
        d.text((35,22),'SkillForge',font=font(36),fill=aqua)
        d.text((280,27),caption,font=font(31),fill=white)
        d.text((1560,15),label,font=font(22),anchor='rt',fill=aqua)
        d.text((1560,52),f'SYNTHETIC DEMO    {i:02} / {len(clips)}',font=font(17),anchor='rt',fill='#b9cadc')
        d.rectangle((0,94,1600*i//len(clips),99),fill=aqua)
        bar.save(tmp/'bar.png')
        scale='scale=-2:800' if wide else 'crop=912:708:184:26,scale=-2:800'
        # Focus on the active card instead of the dimmed dashboard.
        if a in ('01','05','history','started','paused'):
            scale='crop=742:422:268:170,scale=-2:800'
        elif a in ('04','review','interview'):
            scale='crop=740:380:270:0,scale=-2:800'
        elif a=='brief':
            scale='crop=820:594:84:150,scale=-2:800'
        elif a=='09':
            scale='crop=764:484:258:0,scale=-2:800'
        elif a=='browse':
            start=t[b]+0.1
            duration=1.25
        elif a=='plan':
            start=t[b]-0.44
            duration=1.72
        filt=f'[0:v]setpts=(PTS-STARTPTS)*{seconds/duration:.6f},fps=25,{scale},pad=1600:900:(ow-iw)/2:100:color=0x091629,setsar=1,tpad=stop_mode=clone:stop_duration={seconds}[screen];[screen][1:v]overlay=0:0'
        parts.append(tmp/f'{i}.mp4')
        run('-ss',round(start,3),'-t',round(duration,3),'-i',film/(role+'.webm'),'-i',tmp/'bar.png','-filter_complex',filt,'-t',seconds,*encode,parts[-1])
        print('Rendered',i,flush=True)
    for section,heading,lines in [
        ('API TESTS','What happens behind the scenes?',[
            'Email verification, password reset and session revocation',
            'Recruiter approval, resume ownership and private drafts',
            'Candidate matching, vacancy expiry and hiring progress']),
        ('LIVE CHECKS','Connected services',[
            'Gemini analyzed a synthetic resume.',
            'Apify returned a live job listing.',
            'Google sign-in succeeded and the verification email arrived.'])]:
        card=Image.new('RGB',(1600,900),navy)
        d=ImageDraw.Draw(card)
        d.text((100,85),'SkillForge    /    '+section,font=font(34),fill=aqua)
        d.text((100,198),heading,font=font(69),fill=white)
        for j,line in enumerate(lines):
            y=375+j*133
            d.line((105,y-22,1495,y-22),fill='#334b68',width=2)
            d.text((110,y),f'0{j+1}',font=font(37),fill=aqua)
            d.text((220,y),line,font=font(38),fill=white)
        card.save(tmp/'card.png')
        parts.append(tmp/(section.replace(' ','')+'.mp4'))
        run('-loop','1','-framerate',25,'-i',tmp/'card.png','-t',6,*encode,parts[-1])
    slate(True)
    (tmp/'list.txt').write_text(''.join("file '"+p.name+"'\n" for p in parts))
    run('-f','concat','-i',tmp/'list.txt','-c:v','libx264','-preset','veryfast','-crf','17','-threads','2','-pix_fmt','yuv420p','-movflags','+faststart',out/'SkillForge.mp4')
