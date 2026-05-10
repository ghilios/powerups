using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Adds a custom image pattern (FITS keyword) computed from an arbitrary expression to every image saved by NINA.</summary>
[ExportMetadata("Name", "Add Image Pattern")]
[ExportMetadata("Description", "Add an image pattern for file naming")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class AddImagePattern : SequenceItem, IValidatable
{
	public class ImagePatternExpr
	{
		public ImagePattern Pattern;

		public Expr Expr;

		public ImagePatternExpr(ImagePattern p, Expr e)
		{
			Pattern = p;
			Expr = e;
		}
	}

	public static IOptionsVM OptionsVM;

	public static readonly string VALID_SYMBOL = "^[A-Z]+$";

	private string ImagePatternAdded = string.Empty;

	public static IList<ImagePatternExpr> ImagePatterns = new List<ImagePatternExpr>();

	[JsonProperty]
	public Expr Expr { get; set; }

	[JsonProperty]
	public string Identifier { get; set; } = string.Empty;

	public IList<string> Issues { get; set; }

	[JsonProperty]
	public string PatternDescription { get; set; } = string.Empty;

	[ImportingConstructor]
	public AddImagePattern(IOptionsVM options)
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
		Expr = new Expr((ISequenceEntity)this);
		OptionsVM = options;
	}

	public AddImagePattern(AddImagePattern copyMe)
		: this(OptionsVM)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			Expr = new Expr((ISequenceEntity)this, copyMe.Expr.Expression);
			Identifier = copyMe.Identifier;
		}
	}

	public override object Clone()
	{
		return new AddImagePattern(this);
	}

	public override string ToString()
	{
		return $"AddImagePattern: {Identifier}, Expr: {Expr}";
	}

	public bool Validate()
	{
		if (!Symbol.IsAttachedToRoot((ISequenceEntity)this))
		{
			return true;
		}
		IList<string> list = new List<string>();
		if (Identifier.Length != 0)
		{
			Expr expr = Expr;
			if ((expr == null || expr.Expression.Length != 0) && this.Description.Length != 0)
			{
				if (!Regex.IsMatch(Identifier, VALID_SYMBOL))
				{
					list.Add("The name of an image pattern token must be all uppercase alphabetic characters");
				}
				else if (ImagePatternAdded.Length == 0)
				{
					string patternDescription = PatternDescription;
					ImagePatterns.Add(new ImagePatternExpr(new ImagePattern("$$" + Identifier + "$$", patternDescription, "Sequencer Powerups"), Expr));
					OptionsVM.AddImagePattern(new ImagePattern("$$" + Identifier + "$$", patternDescription, "Sequencer Powerups")
					{
						Value = "6.66"
					});
					ImagePatternAdded = Identifier;
					Notification.ShowInformation("Image pattern '" + Identifier + "' added");
				}
				goto IL_011f;
			}
		}
		list.Add("A name, value, and description must be specified");
		goto IL_011f;
		IL_011f:
		Expr.Validate();
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return Task.CompletedTask;
	}
}
