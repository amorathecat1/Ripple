import os
from playwright.sync_api import sync_playwright
with sync_playwright() as pw:
 b=pw.chromium.launch(executable_path=os.environ.get('BROWSER_BIN','/tmp/chromium'),args=['--no-sandbox'])
 p=b.new_page(viewport=dict(width=1280,height=800));errors=[]
 p.on('pageerror',lambda e: errors.append(str(e)))
 options=dict(startup=False,dashboard=True,auto=True,mods=False,sfx='',intro='same',fallback=False,mode='Interrupt',limit=10,gap=0,duplicates=False,parallel=3,skipCommands=True,spacing=3,listCooldown=20,listCap=3)
 db=dict(settings=options,items=[],intros=[],client='',channel='demo',folder='test',mute=False,rewards=[],obsPort=4455,obsSource='')
 state=dict(db=db,status='Connected as demo',activity='Ready',code='',ownerState='Linked',ownerCode='',broadcastName='First',category='Minecraft',events='Connected',live='12',saved=True,warning='',queued=0,active=0,rewardStatus='Disabled',obsStatus='Not connected',lanUrl='',lanKey='',lanStatus='Off')
 def route(r):
  url=r.request.url.split('/')[-1]
  if not url:return r.fulfill(path='Ripple/index.html',content_type='text/html')
  body=r.request.post_data_json
  if url=='rewardSave':db['rewards'].append(body)
  if url=='settings':db['settings']=body
  if url=='change':
   assert body==dict(title="Second",game="Just Chatting")
   state.update(broadcastName=body['title'],category=body['game'])
  if url=='intro':db['intros'].append(body['entry'])
  v={'state':state,'scan':['one.mp3'],'guide':[],'devices':{'x':'Cable A','y':'Cable B'},'categories':[dict(id='12',name='Just Chatting')],'change':'Updated','tryIntro':'Hello Ginger','folder':'X','browse':'one.mp3','rewards':[dict(id='reward1',title='Scary sound')]}.get(url,True)
  r.fulfill(json=v)
 p.route('**/*',route);p.set_default_timeout(3000);p.goto('http://127.0.0.1:8750/')
 p.wait_for_selector('#heading:text("Sound effects")')
 p.click('aside button:text("Settings")')
 p.select_option('#sfx','x');p.select_option('#intro','y');p.select_option('#playMode','Queue');p.uncheck('#dashboard');p.click('#settingsForm button.primary')
 p.wait_for_selector('#notice:text("Settings saved")')
 assert db['settings']['sfx']=='x' and db['settings']['mode']=='Queue' and not db['settings']['dashboard']
 p.click('aside button:text("Viewer intros")');p.click('#introPanel button.primary');p.fill('#viewer','Ginger');p.fill('#greeting','Hi {user}');p.click('#tryIntro');p.wait_for_selector('#sampleIntro:text("Hello")');p.click('#introForm button.primary');p.wait_for_selector('#introRows strong')
 p.click('aside button:text("Stream controls")');p.fill('#streamTitle','Second');p.fill('#game','Just Chatting');p.wait_for_selector('#games option',state='attached');p.click('#updateStream button.primary');p.wait_for_selector('#current:text("Second")')
 p.click('aside button:text("Reward actions")');p.click('#rewardPanel button:text("Refresh Twitch rewards")');p.select_option('#rewardSelect','reward1');p.click('#rewardForm button:text("Choose file")');p.wait_for_selector('#rewardPath:text("one.mp3")');p.click('#rewardForm button.primary');p.wait_for_selector('#rewardRows strong:text("Scary sound")');assert db['rewards'][0]['file']=='one.mp3'
 p.click('aside button:text("Sound effects")');p.click('#add');p.wait_for_selector('#library')
 print('UI',errors);assert not errors
