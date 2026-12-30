using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Threading;

namespace AppNest {
    internal sealed partial class PanelWindow {
        internal AppList PickerList;
        public void Picker(){
            if(mode=="picker" && PickerList!=null){PickerList.Search.Focus();PickerList.Search.SelectAll();return;}
            double viewport=Math.Min(460,Math.Max(184,Tile.WorkArea.Height-Outer*2-182));
            PutCard(182+viewport,"picker");
            Header("Add apps",Glass.Pill("Files","\uE8B7",Browse),Glass.Pill("Done","\uE73E",delegate{Home(160.0*Folder.Pins.Count);}));
            PickerList=new AppList(this,viewport);
            PickerList.Search.Focus();
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
                if(PickerList!=null&&!closed&&mode=="picker")PickerList.Search.Focus();
            }));
            if(installed==null && !loading){
                loading=true;
                host.Apps.GetApps(delegate(List<Pin> items){
                    loading=false;if(closed)return;
                    installed=items;if(PickerList!=null)PickerList.Load(items);
                });
            }else if(installed!=null)PickerList.Load(installed);
        }

        internal sealed class AppList {
            const int RowHeight=46;
            const string Alphabet="#ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            readonly PanelWindow panel;
            internal readonly TextBox Search;
            internal readonly ScrollViewer View;
            readonly Canvas list;
            readonly TextBlock hint, count, status;
            readonly Button clear;
            readonly Dictionary<char,Button> letters=new Dictionary<char,Button>();
            readonly Dictionary<char,int> jumps=new Dictionary<char,int>();
            readonly List<Entry> slots=new List<Entry>();
            readonly DispatcherTimer later=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(65)};
            List<Pin> all=new List<Pin>(),matches=new List<Pin>();
            bool ready,disposed;
            int cursor=-1;
            char highlighted;
            internal int ResultCount{get{return matches.Count;}}
            internal int RowCount{get{return slots.Count;}}
            internal bool HintVisible{get{return hint.Visibility==Visibility.Visible;}}
            sealed class Entry {
                internal Button Button;
                internal TextBlock Name,Check;
                internal Grid Art;
                internal int Index=-1;
                internal Pin Item;
                internal bool Loaded;
            }
            public AppList(PanelWindow owner,double height){
                panel=owner;
                var field=new Border{Height=46,CornerRadius=new CornerRadius(15),Margin=new Thickness(2,0,2,12),
                    BorderThickness=new Thickness(1),Background=Glass.Light?Glass.B("#86FFFFFF"):Glass.B("#43020818"),
                    BorderBrush=Glass.Light?Glass.B("#37213866"):Glass.B("#47FFFFFF")};
                var dock=new DockPanel{Margin=new Thickness(14,0,8,0)};
                var lens=Glass.Glyph("\uE721",16);lens.Foreground=Glass.Soft;lens.Margin=new Thickness(0,0,12,0);dock.Children.Add(lens);
                clear=Glass.Button(Glass.Glyph("\uE711",12),"Clear search",delegate{Search.Clear();Search.Focus();},true,14);
                clear.Width=clear.Height=27;clear.Visibility=Visibility.Hidden;
                DockPanel.SetDock(clear,Dock.Right);dock.Children.Add(clear);
                var stack=new Grid{VerticalAlignment=VerticalAlignment.Center,Height=30};
                Search=new TextBox{Background=Brushes.Transparent,Foreground=Glass.Ink,CaretBrush=Glass.Ink,FontSize=15,
                    Padding=new Thickness(0),BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
                    HorizontalContentAlignment=HorizontalAlignment.Left,MaxLength=100,AcceptsReturn=false,TextWrapping=TextWrapping.NoWrap};
                AutomationProperties.SetName(Search,"Search installed apps");
                hint=Glass.Text("Search installed apps",15);hint.Foreground=Glass.Soft;hint.Opacity=.78;
                hint.Margin=new Thickness(4,0,0,0);hint.IsHitTestVisible=false;
                stack.Children.Add(hint);stack.Children.Add(Search);dock.Children.Add(stack);
                field.Child=dock;owner.body.Children.Add(field);
                field.PreviewMouseDown+=delegate{if(!Search.IsKeyboardFocusWithin)Search.Focus();};
                Search.GotKeyboardFocus+=delegate{field.BorderBrush=Glass.Light?Glass.B("#786181C7"):Glass.B("#8ABAE1FF");};
                Search.LostKeyboardFocus+=delegate{field.BorderBrush=Glass.Light?Glass.B("#37213866"):Glass.B("#47FFFFFF");};
                Search.TextChanged+=delegate{Filter();};
                Search.PreviewKeyDown+=Keys;
                var content=new DockPanel{Height=height};
                int lanes=height>=405?1:height>=255?2:3;
                var index=new UniformGrid{Rows=(27+lanes-1)/lanes,Columns=lanes,Width=lanes==1?29:lanes*21,Margin=new Thickness(6,0,0,0)};
                foreach(char c in Alphabet) {
                    char key=c;var caption=Glass.Text(c.ToString(),11.5,true);caption.HorizontalAlignment=HorizontalAlignment.Center;
                    var b=Glass.Button(caption,"Jump to "+key,delegate{Jump(key);},false,6);
                    b.ToolTip=null;b.Focusable=false;b.IsEnabled=false;b.Opacity=.28;
                    letters.Add(c,b);index.Children.Add(b);
                }
                DockPanel.SetDock(index,Dock.Right);content.Children.Add(index);
                list=new Canvas{Background=Brushes.Transparent,Height=0};
                View=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,Focusable=false};
                Glass.StyleScroll(View);
                var container=new Grid();container.Children.Add(View);
                status=Glass.Text("Loading installed apps…",14);status.Foreground=Glass.Soft;status.TextAlignment=TextAlignment.Center;
                status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(18);status.IsHitTestVisible=false;
                container.Children.Add(status);content.Children.Add(container);owner.body.Children.Add(content);
                count=Glass.Text("",13,true);count.Foreground=Glass.Soft;count.Margin=new Thickness(6,10,2,0);count.Height=22;owner.body.Children.Add(count);
                for(int i=0;i<Math.Ceiling(height/RowHeight)+2;i++)AddSlot();
                View.ScrollChanged+=delegate{Paint();};
                list.SizeChanged+=delegate{Paint();};
                later.Tick+=delegate{later.Stop();LoadPictures();};
            }
            public void Dispose(){
                disposed=true;later.Stop();panel.host.Apps.EndPreview();
                slots.Clear();list.Children.Clear();
            }
            internal static char Group(string name){
                if(String.IsNullOrWhiteSpace(name))return '#';
                char c=Char.ToUpperInvariant(name.TrimStart()[0]);return c>='A'&&c<='Z'?c:'#';
            }
            public void Load(List<Pin> source){
                if(disposed)return;
                all=source.OrderBy(p=>Group(p.Name)).ThenBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
                ready=true;Filter();
            }
            internal static int Rank(string name,string query){
                if(query.Length==0)return 0;
                string n=name.ToLowerInvariant();
                if(n==query)return 0;
                if(n.StartsWith(query,StringComparison.Ordinal))return 1;
                if(n.Contains(query))return 2;
                string[] tokens=query.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                if(tokens.Length>1 && tokens.All(t=>n.Contains(t)))return 3;
                var words=n.Split(new[]{' ','.','-','_'},StringSplitOptions.RemoveEmptyEntries);
                var acronym=new string(words.Select(w=>w[0]).ToArray());
                if(acronym.StartsWith(query,StringComparison.Ordinal))return 4;
                return 99;
            }
            void Filter(){
                if(disposed)return;
                hint.Visibility=Search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                clear.Visibility=Search.Text.Length==0?Visibility.Hidden:Visibility.Visible;
                if(!ready)return;
                string q=Search.Text.Trim().ToLowerInvariant();
                matches=q.Length==0?all:all.Select(p=>new{App=p,Score=Rank(p.Name,q)})
                    .Where(t=>t.Score<99).OrderBy(t=>t.Score).Select(t=>t.App).ToList();
                jumps.Clear();
                for(int i=0;i<matches.Count;i++) {
                    char letter=Group(matches[i].Name);if(!jumps.ContainsKey(letter))jumps[letter]=i;
                }
                foreach(var pair in letters){
                    pair.Value.IsEnabled=jumps.ContainsKey(pair.Key);
                    pair.Value.Opacity=pair.Value.IsEnabled?1:.26;
                    pair.Value.Background=Brushes.Transparent;
                }
                highlighted='\0';cursor=q.Length>0&&matches.Count>0?0:-1;
                list.Height=matches.Count*RowHeight;
                status.Visibility=matches.Count==0?Visibility.Visible:Visibility.Collapsed;
                status.Text=all.Count==0?"No installed apps found. Use Files to add a shortcut.":"No matching apps. Try another name.";
                View.ScrollToTop();Paint(0);Counts();
            }
            void Counts(){
                count.Text=String.Format("{0} {1}    ·    {2} in {3}",matches.Count,matches.Count==1?"app":"apps",panel.Folder.Pins.Count,panel.Folder.Name);
            }
            void Jump(char key){
                if(!jumps.ContainsKey(key))return;
                cursor=jumps[key];View.ScrollToVerticalOffset(cursor*RowHeight);
                Paint(Math.Min(cursor*RowHeight,View.ScrollableHeight));Search.Focus();
            }
            void Keys(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter){if(matches.Count>0)Toggle(matches[Math.Max(cursor,0)]);e.Handled=true;return;}
                if(matches.Count==0)return;
                int step;
                if(e.Key==Key.Down)step=1;
                else if(e.Key==Key.Up)step=-1;
                else if(e.Key==Key.PageDown)step=Math.Max(1,(int)(View.ViewportHeight/RowHeight));
                else if(e.Key==Key.PageUp)step=-Math.Max(1,(int)(View.ViewportHeight/RowHeight));
                else return;
                cursor=Math.Max(0,Math.Min(matches.Count-1,cursor+step));
                if(cursor*RowHeight<View.VerticalOffset)View.ScrollToVerticalOffset(cursor*RowHeight);
                else if((cursor+1)*RowHeight>View.VerticalOffset+View.ViewportHeight)
                    View.ScrollToVerticalOffset((cursor+1)*RowHeight-View.ViewportHeight);
                e.Handled=true;Paint();
            }
            void AddSlot(){
                var slot=new Entry();
                var line=new DockPanel();
                slot.Check=Glass.Glyph("\uE710",14);slot.Check.Width=28;
                DockPanel.SetDock(slot.Check,Dock.Right);line.Children.Add(slot.Check);
                slot.Art=new Grid{Width=32,Height=32,Margin=new Thickness(0,0,13,0)};line.Children.Add(slot.Art);
                slot.Name=Glass.Text("",14);line.Children.Add(slot.Name);
                var button=Glass.Button(line,"App",delegate{if(slot.Item!=null)Toggle(slot.Item);});
                button.Padding=new Thickness(9,0,6,0);button.Height=RowHeight;button.Visibility=Visibility.Collapsed;
                button.ToolTip=null;button.Focusable=false;
                slot.Button=button;slots.Add(slot);list.Children.Add(button);
            }
            void Toggle(Pin item){
                if(disposed)return;
                if(panel.Folder.Pins.Any(p=>p.Same(item)))panel.Folder.Pins.RemoveAll(p=>p.Same(item));
                else panel.Folder.Add(item);
                panel.Changed();Counts();Paint();
            }
            // Keep a small ring of row controls. Each scroll binds only rows that
            // entered the viewport. A fast thumb drag skips intermediate artwork.
            void Paint(double requested=-1){
                if(!ready||disposed)return;
                int first=Math.Max(0,(int)((requested<0?View.VerticalOffset:requested)/RowHeight));
                int start=Math.Max(0,first-1);
                int end=Math.Min(start+slots.Count,matches.Count);
                bool need=false;
                foreach(var s in slots){
                    if(s.Index>=start&&s.Index<end)continue;
                    s.Button.Visibility=Visibility.Collapsed;s.Item=null;s.Art.Children.Clear();s.Index=-1;
                }
                for(int i=start;i<end;i++){
                    var item=matches[i];var s=slots[i%slots.Count];
                    if(s.Item!=item||s.Index!=i){
                        s.Index=i;s.Item=item;s.Name.Text=item.Name;s.Loaded=false;
                        s.Art.Children.Clear();Canvas.SetTop(s.Button,i*RowHeight);
                        s.Button.Visibility=Visibility.Visible;
                    }
                    need|=!s.Loaded;
                    s.Button.Width=Math.Max(0,list.ActualWidth-3);
                    bool added=panel.Folder.Pins.Any(p=>p.Same(item));
                    s.Check.Text=added?"\uE73E":"\uE710";
                    s.Check.Foreground=added?(Glass.Light?Glass.B("#00614A"):Glass.B("#85FFDA")):Glass.Soft;
                    s.Button.Background=cursor==i?Glass.Fill:Brushes.Transparent;
                    AutomationProperties.SetName(s.Button,(added?"Remove from collection: ":"Add to collection: ")+item.Name);
                }
                if(first<matches.Count) {
                    int active=cursor>=first&&cursor<first+Math.Max(1,(int)(View.ViewportHeight/RowHeight))?cursor:first;
                    char mark=Group(matches[active].Name);
                    if(mark!=highlighted){
                        if(letters.ContainsKey(highlighted))letters[highlighted].Background=Brushes.Transparent;
                        highlighted=mark;letters[mark].Background=Glass.Hover;
                    }
                }
                if(need){later.Stop();later.Start();}
            }
            void LoadPictures(){
                if(disposed)return;
                foreach(var s in slots) {
                    if(s.Item==null||s.Loaded)continue;
                    s.Loaded=true;s.Art.Children.Add(Glass.Icon(panel.host.Apps,s.Item,32,false,true));
                }
            }
        }
    }
}
